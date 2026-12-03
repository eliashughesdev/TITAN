using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TitanMDM.Api.Controllers;

/// <summary>
/// Recursos públicos para instalar TitanMDM como aplicación (PWA).
///
/// Sirve SOLO la parte pública de la CA interna (TitanMDM-RootCA.cer),
/// generada por deploy\Setup-TitanMDM-Https.ps1. Al exponerse bajo /api
/// funciona desde cualquier origen (IP, Tailscale, titanmdm.local,
/// :3020 o IIS) sin depender de que el dispositivo resuelva un nombre.
/// </summary>
[ApiController]
[Route("api/pwa")]
[AllowAnonymous]
public sealed class PwaController : ControllerBase
{
    public const string RootCaFileName = "TitanMDM-RootCA.cer";

    private readonly string _rootCaPath;

    private readonly string[] _httpsUrls;

    public PwaController(IConfiguration configuration)
    {
        // Direcciones HTTPS publicadas (las fija deploy/Update-TitanMDM.ps1 en CORS).
        _httpsUrls =
            (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
                .Where(url => url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                .Select(url => url.TrimEnd('/'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        var configured = configuration["Pwa:RootCertificatePath"];

        _rootCaPath =
            string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "TitanMDM",
                    "certs",
                    RootCaFileName)
                : configured;
    }

    /// <summary>
    /// Descarga del certificado raíz. Content-Type x-x509-ca-cert +
    /// attachment: Safari (iOS) ofrece instalar el perfil y Chrome
    /// (Android) lo descarga sin abrir pestañas en blanco.
    /// </summary>
    [HttpGet("root-ca")]
    public IActionResult DownloadRootCa()
    {
        var certificate = LoadRootCa();

        if (certificate is null)
        {
            return NotFound(new { message = "El certificado raíz aún no está publicado en este servidor." });
        }

        Response.Headers.CacheControl = "no-cache";

        return File(
            certificate.RawData,
            "application/x-x509-ca-cert",
            RootCaFileName);
    }

    /// <summary>Datos para que el usuario verifique lo que instala.</summary>
    [HttpGet("root-ca/info")]
    public IActionResult RootCaInfo()
    {
        var certificate = LoadRootCa();

        if (certificate is null)
        {
            return Ok(new { available = false, httpsUrls = _httpsUrls });
        }

        return Ok(
            new
            {
                available = true,
                httpsUrls = _httpsUrls,
                subject = certificate.GetNameInfo(X509NameType.SimpleName, false),
                notAfterUtc = certificate.NotAfter.ToUniversalTime(),
                sha256 = Convert.ToHexString(SHA256.HashData(certificate.RawData))
                    .Chunk(2)
                    .Select(pair => new string(pair))
                    .Aggregate((left, right) => $"{left}:{right}")
            });
    }

    private X509Certificate2? LoadRootCa()
    {
        if (!System.IO.File.Exists(_rootCaPath))
        {
            return null;
        }

        try
        {
            var certificate = X509CertificateLoader.LoadCertificateFromFile(_rootCaPath);

            // Defensa: solo se publica un certificado de CA sin clave privada.
            var isCa =
                certificate.Extensions
                    .OfType<X509BasicConstraintsExtension>()
                    .Any(extension => extension.CertificateAuthority);

            return isCa && !certificate.HasPrivateKey ? certificate : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
