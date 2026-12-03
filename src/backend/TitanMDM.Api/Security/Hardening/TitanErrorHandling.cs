using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace TitanMDM.Api.Security.Hardening;

/// <summary>
/// Identificador de correlacion por peticion.
///
/// Acepta un X-Correlation-Id entrante valido (para seguir una operacion
/// entre agente, proxy y API); si no hay, usa el TraceIdentifier. Se devuelve
/// siempre en la cabecera de respuesta y se agrega al scope de logging.
/// </summary>
public sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private const string ItemKey = "TitanMDM.CorrelationId";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(
        RequestDelegate next,
        ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public static string Get(
        HttpContext context)
    {
        return context.Items.TryGetValue(ItemKey, out var value) &&
               value is string id
            ? id
            : context.TraceIdentifier;
    }

    public static string Resolve(
        string? incoming,
        string fallback)
    {
        return !string.IsNullOrWhiteSpace(incoming) &&
               SafeId().IsMatch(incoming)
            ? incoming
            : fallback;
    }

    public async Task InvokeAsync(
        HttpContext context)
    {
        var id =
            Resolve(
                context.Request.Headers[HeaderName].ToString(),
                context.TraceIdentifier);

        context.Items[ItemKey] = id;

        // OnStarting: la cabecera sobrevive aunque el manejador de
        // excepciones limpie la respuesta.
        context.Response.OnStarting(
            () =>
            {
                context.Response.Headers[HeaderName] = id;
                return Task.CompletedTask;
            });

        using (_logger.BeginScope(
                   new Dictionary<string, object>
                   {
                       ["CorrelationId"] = id
                   }))
        {
            await _next(context);
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9:._-]{1,64}\z")]
    private static partial Regex SafeId();
}

/// <summary>
/// Convierte excepciones no controladas en un ProblemDetails 500 sin trazas
/// internas. Los errores que los controladores ya manejan (BadRequest,
/// NotFound, etc.) no pasan por aqui, asi que su formato no cambia.
/// </summary>
public sealed class TitanExceptionHandler : IExceptionHandler
{
    public const string GenericMessage =
        "Ocurrio un error inesperado. Si persiste, informe el codigo de correlacion a soporte.";

    private readonly IProblemDetailsService _problemDetails;
    private readonly ILogger<TitanExceptionHandler> _logger;

    public TitanExceptionHandler(
        IProblemDetailsService problemDetails,
        ILogger<TitanExceptionHandler> logger)
    {
        _problemDetails = problemDetails;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException &&
            httpContext.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerro la conexion: no es un error del servidor.
            httpContext.Response.StatusCode = 499;
            return true;
        }

        var correlationId =
            CorrelationIdMiddleware.Get(httpContext);

        _logger.LogError(
            exception,
            "Unhandled exception on {Method} {Path}. CorrelationId={CorrelationId}",
            httpContext.Request.Method,
            httpContext.Request.Path.Value,
            correlationId);

        httpContext.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        var problem =
            new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Error interno del servidor.",
                Detail = GenericMessage
            };

        problem.Extensions["message"] = GenericMessage;
        problem.Extensions["correlationId"] = correlationId;

        return await _problemDetails.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = problem
            });
    }
}

/// <summary>
/// Cabeceras defensivas en las respuestas del API (tambien cuando se sirve
/// detras de "vite preview", que no aplica el web.config de IIS). Solo se
/// agregan si la respuesta no las trae ya.
/// </summary>
public sealed class ApiSecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public ApiSecurityHeadersMiddleware(
        RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(
        HttpContext context)
    {
        context.Response.OnStarting(
            () =>
            {
                var headers = context.Response.Headers;

                headers.TryAdd("X-Content-Type-Options", "nosniff");
                headers.TryAdd("X-Frame-Options", "SAMEORIGIN");
                headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");

                return Task.CompletedTask;
            });

        return _next(context);
    }
}

public static class TitanErrorHandlingExtensions
{
    public static IServiceCollection AddTitanErrorHandling(
        this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<TitanExceptionHandler>();

        return services;
    }

    /// <summary>
    /// Middleware de correlacion, cabeceras y errores. En Development se
    /// conserva la pagina de excepciones del desarrollador salvo que
    /// "Security:ExceptionHandler:Enabled" se fuerce a true.
    /// </summary>
    public static WebApplication UseTitanHardening(
        this WebApplication app)
    {
        var configuration = app.Configuration;

        app.UseMiddleware<CorrelationIdMiddleware>();

        if (configuration.GetValue(
                "Security:Headers:Enabled",
                true))
        {
            app.UseMiddleware<ApiSecurityHeadersMiddleware>();
        }

        if (configuration.GetValue(
                "Security:ExceptionHandler:Enabled",
                !app.Environment.IsDevelopment()))
        {
            app.UseExceptionHandler();
        }

        return app;
    }
}
