using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

using TitanMDM.Api.Controllers;

namespace TitanMDM.IntegrationTests.Security;

public sealed class PwaControllerTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "titan-pwa-" + Guid.NewGuid().ToString("N"));

    public PwaControllerTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void ServesPublicRootCaAsAttachmentWithCertificateMimeType()
    {
        var path = WriteCertificate(isCa: true, includePrivateKey: false);
        var controller = Create(path);

        var result = Assert.IsType<FileContentResult>(controller.DownloadRootCa());

        Assert.Equal("application/x-x509-ca-cert", result.ContentType);
        Assert.Equal("TitanMDM-RootCA.cer", result.FileDownloadName);
        Assert.NotEmpty(result.FileContents);

        var info = Assert.IsType<OkObjectResult>(controller.RootCaInfo());
        Assert.Contains("available = True", info.Value!.ToString());
    }

    [Fact]
    public void RefusesNonCaCertificates()
    {
        var controller = Create(WriteCertificate(isCa: false, includePrivateKey: false));

        Assert.IsType<NotFoundObjectResult>(controller.DownloadRootCa());
    }

    [Fact]
    public void RefusesFilesWithPrivateKey()
    {
        var controller = Create(WriteCertificate(isCa: true, includePrivateKey: true));

        Assert.IsType<NotFoundObjectResult>(controller.DownloadRootCa());
    }

    [Fact]
    public void ReportsUnavailableWhenNotPublished()
    {
        var controller = Create(Path.Combine(_directory, "missing.cer"));

        Assert.IsType<NotFoundObjectResult>(controller.DownloadRootCa());
        Assert.Contains("available = False", Assert.IsType<OkObjectResult>(controller.RootCaInfo()).Value!.ToString());
    }

    private PwaController Create(string path)
    {
        var configuration =
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Pwa:RootCertificatePath"] = path })
                .Build();

        return new PwaController(configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private string WriteCertificate(bool isCa, bool includePrivateKey)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Test CA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(isCa, false, 0, true));

        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));

        var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + (includePrivateKey ? ".pfx" : ".cer"));
        File.WriteAllBytes(path, includePrivateKey ? certificate.Export(X509ContentType.Pfx) : certificate.Export(X509ContentType.Cert));
        return path;
    }
}
