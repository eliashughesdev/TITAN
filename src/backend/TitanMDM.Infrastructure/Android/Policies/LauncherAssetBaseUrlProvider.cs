using System.Net;

namespace TitanMDM.Infrastructure.Android.Policies;

/// <summary>
/// URL base absoluta del servidor TitanMDM desde la que los equipos
/// descargan los recursos del Titan Launcher (logo y fondo).
/// </summary>
public interface ILauncherAssetBaseUrlProvider
{
    /// <summary>
    /// URL base (http/https, sin credenciales) o null si no hay ninguna
    /// utilizable. Nunca devuelve direcciones de loopback.
    /// </summary>
    string? Resolve();
}

/// <summary>
/// Reglas comunes para elegir la URL base.
/// </summary>
public static class LauncherAssetBaseUrl
{
    /// <summary>
    /// Primera candidata válida: absoluta, http/https, sin credenciales y
    /// que no apunte a loopback (los equipos no llegarían a 127.0.0.1).
    /// Devuelve la forma normalizada "esquema://host[:puerto]/".
    /// </summary>
    public static string? FirstUsable(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate) ||
                !Uri.TryCreate(candidate.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(uri.UserInfo) ||
                string.IsNullOrWhiteSpace(uri.IdnHost) ||
                IsLoopback(uri.IdnHost) ||
                IsPlaceholder(uri.IdnHost))
            {
                continue;
            }

            return uri.GetLeftPart(UriPartial.Authority) + "/";
        }

        return null;
    }

    private static bool IsLoopback(string host)
    {
        var normalized = host.Trim().TrimEnd('.').Trim('[', ']').ToLowerInvariant();

        return normalized is "localhost" or "0.0.0.0" or "::" ||
               (IPAddress.TryParse(normalized, out var address) && IPAddress.IsLoopback(address));
    }

    // Valores de ejemplo de las plantillas de configuración.
    private static bool IsPlaceholder(string host)
    {
        var normalized = host.Trim().ToLowerInvariant();

        return normalized.EndsWith("empresa.local", StringComparison.Ordinal) ||
               normalized.Contains("tu-servidor", StringComparison.Ordinal) ||
               normalized.EndsWith("example.com", StringComparison.Ordinal);
    }
}

/// <summary>
/// Implementación sin contexto HTTP: solo la configuración.
/// </summary>
public sealed class ConfiguredLauncherAssetBaseUrlProvider : ILauncherAssetBaseUrlProvider
{
    private readonly string? _configured;

    public ConfiguredLauncherAssetBaseUrlProvider(string? configured)
    {
        _configured = configured;
    }

    public string? Resolve() => LauncherAssetBaseUrl.FirstUsable(_configured);
}
