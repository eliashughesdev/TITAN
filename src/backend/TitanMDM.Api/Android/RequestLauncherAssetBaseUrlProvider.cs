using Microsoft.Extensions.Options;

using TitanMDM.Infrastructure.Android;
using TitanMDM.Infrastructure.Android.Policies;

namespace TitanMDM.Api.Android;

/// <summary>
/// URL base para los recursos del Titan Launcher (on-premise).
/// Orden: AndroidManagement:LauncherAssetBaseUrl configurada → dirección con
/// la que el administrador abrió la consola (Origin; la consola reenvía /api
/// al API) → host de la petición (respetando X-Forwarded-*) → URL pública
/// del servidor para agentes. Nunca devuelve loopback ni dominios de ejemplo.
/// </summary>
public sealed class RequestLauncherAssetBaseUrlProvider : ILauncherAssetBaseUrlProvider
{
    private readonly AndroidManagementOptions _options;
    private readonly IConfiguration _configuration;
    private readonly IHttpContextAccessor _http;

    public RequestLauncherAssetBaseUrlProvider(
        IOptions<AndroidManagementOptions> options,
        IConfiguration configuration,
        IHttpContextAccessor http)
    {
        _options = options.Value;
        _configuration = configuration;
        _http = http;
    }

    public string? Resolve()
    {
        var request = _http.HttpContext?.Request;

        string? origin = null;
        string? forwarded = null;
        string? direct = null;

        if (request is not null)
        {
            origin = request.Headers.Origin.FirstOrDefault();

            var forwardedHost = request.Headers["X-Forwarded-Host"].FirstOrDefault();
            var forwardedProto = request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? request.Scheme;
            if (!string.IsNullOrWhiteSpace(forwardedHost))
            {
                forwarded = $"{forwardedProto}://{forwardedHost.Split(',')[0].Trim()}";
            }

            if (request.Host.HasValue)
            {
                direct = $"{request.Scheme}://{request.Host.Value}";
            }
        }

        return LauncherAssetBaseUrl.FirstUsable(
            _options.LauncherAssetBaseUrl,
            origin,
            forwarded,
            direct,
            _configuration["WindowsAgentDistribution:PublicServerUrl"],
            _configuration["Application:FrontendUrl"]);
    }
}
