using System.Globalization;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;

namespace TitanMDM.Api.Security.Hardening;

/// <summary>
/// Limites de peticiones por IP para los endpoints anonimos sensibles
/// (login, intercambio Entra, inscripcion de dispositivos).
///
/// Se configura en "Security:RateLimiting". Con Enabled=false las politicas
/// siguen existiendo pero no limitan nada, de modo que los atributos
/// [EnableRateLimiting] nunca fallan por una politica inexistente.
///
/// Los endpoints de agentes ya inscritos (heartbeat, comandos, ubicacion) NO
/// se limitan: muchos equipos de una localidad comparten IP publica (NAT) y
/// un limite por IP cortaria su sondeo.
/// </summary>
public sealed class TitanRateLimitingOptions
{
    public const string SectionName = "Security:RateLimiting";

    public bool Enabled { get; init; } = true;

    /// <summary>Intentos de login por IP dentro de la ventana.</summary>
    public int AuthPermitLimit { get; init; } = 20;

    public int AuthWindowSeconds { get; init; } = 60;

    /// <summary>Validacion/registro de inscripcion por IP dentro de la ventana.</summary>
    public int EnrollmentPermitLimit { get; init; } = 60;

    public int EnrollmentWindowSeconds { get; init; } = 60;
}

public static class TitanRateLimitPolicies
{
    public const string Auth = "titan-auth";

    public const string Enrollment = "titan-enrollment";
}

public static class TitanRateLimitingExtensions
{
    public static IServiceCollection AddTitanRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var options =
            configuration
                .GetSection(TitanRateLimitingOptions.SectionName)
                .Get<TitanRateLimitingOptions>()
            ?? new TitanRateLimitingOptions();

        services.AddRateLimiter(
            limiter =>
            {
                limiter.RejectionStatusCode =
                    StatusCodes.Status429TooManyRequests;

                limiter.OnRejected =
                    WriteRejectionAsync;

                limiter.AddPolicy(
                    TitanRateLimitPolicies.Auth,
                    context => CreatePartition(
                        context,
                        options.Enabled,
                        options.AuthPermitLimit,
                        options.AuthWindowSeconds));

                limiter.AddPolicy(
                    TitanRateLimitPolicies.Enrollment,
                    context => CreatePartition(
                        context,
                        options.Enabled,
                        options.EnrollmentPermitLimit,
                        options.EnrollmentWindowSeconds));
            });

        return services;
    }

    public static string ResolvePartitionKey(
        HttpContext context)
    {
        return context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";
    }

    private static RateLimitPartition<string> CreatePartition(
        HttpContext context,
        bool enabled,
        int permitLimit,
        int windowSeconds)
    {
        if (!enabled)
        {
            return RateLimitPartition.GetNoLimiter(
                "disabled");
        }

        return RateLimitPartition.GetFixedWindowLimiter(
            ResolvePartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, permitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, windowSeconds)),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }

    private static async ValueTask WriteRejectionAsync(
        OnRejectedContext context,
        CancellationToken cancellationToken)
    {
        var response =
            context.HttpContext.Response;

        if (context.Lease.TryGetMetadata(
                MetadataName.RetryAfter,
                out var retryAfter))
        {
            response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds)
                    .ToString(CultureInfo.InvariantCulture);
        }

        context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("TitanMDM.Security.RateLimiting")
            .LogWarning(
                "Rate limit exceeded for {Path} from {RemoteIp}.",
                context.HttpContext.Request.Path.Value,
                ResolvePartitionKey(context.HttpContext));

        await response.WriteAsJsonAsync(
            new
            {
                message =
                    "Demasiadas solicitudes. Espere un momento e intente de nuevo."
            },
            cancellationToken);
    }
}
