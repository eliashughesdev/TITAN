using System.Reflection;

using Microsoft.AspNetCore.Mvc;

using TitanMDM.Api.Controllers;

namespace TitanMDM.IntegrationTests.Applications;

/// <summary>
/// La subida de paquetes acepta APK grandes: el límite multipart por
/// defecto de ASP.NET (128 MB) ya no corta la carga.
/// </summary>
public sealed class SoftwarePackageUploadLimitsTests
{
    private static MethodInfo Upload =>
        typeof(SoftwarePackagesController).GetMethod(nameof(SoftwarePackagesController.Upload))!;

    [Fact]
    public void CuerpoYMultipart_PermitenAlMenos512Mb()
    {
        var size = Upload.GetCustomAttribute<RequestSizeLimitAttribute>();
        var form = Upload.GetCustomAttribute<RequestFormLimitsAttribute>();

        Assert.NotNull(size);
        Assert.NotNull(form);
        Assert.True(form!.MultipartBodyLengthLimit >= 512L * 1024 * 1024);
        Assert.True(SoftwarePackagesController.MaxUploadBytes >= 512L * 1024 * 1024);
    }
}
