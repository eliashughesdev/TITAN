using Microsoft.EntityFrameworkCore;

using TitanMDM.Application.Applications;
using TitanMDM.Application.Commands;
using TitanMDM.Infrastructure.Android.Apk;
using TitanMDM.Infrastructure.Applications;
using TitanMDM.Infrastructure.Commands;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests.Applications;

/// <summary>
/// Subida de APK grandes reales (p. ej. Warehouse Management ~78 MB).
/// Se ejecuta solo si TITAN_REAL_APK apunta a un archivo existente.
/// </summary>
public sealed class RealApkUploadTests
{
    private static string? RealApk()
    {
        var path = Environment.GetEnvironmentVariable("TITAN_REAL_APK");
        return path is not null && File.Exists(path) ? path : null;
    }

    [Fact]
    public void Inspector_LeeManifiestoYFirmaDelApkReal()
    {
        var path = RealApk();
        if (path is null) return;

        var manifest = ApkInspector.ReadManifest(path);
        var certificate = ApkInspector.ReadSigningCertificate(path);

        Assert.False(string.IsNullOrWhiteSpace(manifest.PackageName));
        Assert.True(manifest.VersionCode > 0);
        Assert.NotEmpty(certificate);
    }

    [Fact]
    public async Task Servicio_SubeElApkRealCompleto()
    {
        var path = RealApk();
        if (path is null) return;

        await using var db = new TitanMdmDbContext(
            new DbContextOptionsBuilder<TitanMdmDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options);

        var service = new SoftwareDeploymentService(db, new DeviceCommandService(db, new NullNotifier()));

        await using var stream = File.OpenRead(path);
        var result = await service.UploadPackageAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new CreateSoftwarePackageRequest("WMS", "4.3.0.0", "apk", null),
            Path.GetFileName(path),
            stream);

        Assert.Equal(new FileInfo(path).Length, result.SizeBytes);
        Assert.Equal(1, await db.SoftwarePackages.CountAsync());
    }

    private sealed class NullNotifier : IDeviceCommandNotifier
    {
        public Task NotifyAvailableAsync(Guid deviceId, Guid commandId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NotifyUpdatedAsync(DeviceCommandDto command, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
