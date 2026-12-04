using System.Runtime.CompilerServices;

using Microsoft.EntityFrameworkCore;

using TitanMDM.Domain.Entities;
using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Android.AgentUpdate;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests.Android;

/// <summary>
/// ✅ OTA del agente: el equipo pregunta al servidor si hay un agente más
/// nuevo en el Catálogo y lo descarga sin USB/ADB. Solo se sirve el APK
/// cuyo paquete es com.titanmdm.agent (no cualquier paquete del tenant).
/// </summary>
public sealed class AndroidAgentUpdateServiceTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "titan-agent-ota-" + Guid.NewGuid().ToString("N"));

    private static string SampleApk =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "android", "titan-e2e-sample.apk");

    private static string AgentApk([CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "deploy", "app-debug.apk"));

    public AndroidAgentUpdateServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task AgenteEnElCatalogo_SeOfreceConVersionYSha256()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var agent = await SeedPackageAsync(db, device.OrganizationId, AgentApk(), "agent.apk");
        await SeedPackageAsync(db, device.OrganizationId, SampleApk, "sample.apk");

        var update = await new AndroidAgentUpdateService(db, _root).GetLatestAsync(device.Id);

        Assert.NotNull(update);
        Assert.Equal(AndroidAgentUpdateService.AgentPackageName, update!.PackageName);
        Assert.Equal(agent.Id, update.PackageId);
        Assert.True(update.VersionCode >= 10);
        Assert.Equal(agent.Sha256, update.Sha256);
        Assert.Equal($"/api/device/agent-update/{agent.Id:D}/apk", update.DownloadUrl);
    }

    [Fact]
    public async Task SinAgentePublicado_NoHayActualizacion()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        await SeedPackageAsync(db, device.OrganizationId, SampleApk, "sample.apk");

        var corrupt = Path.Combine(_root, "corrupt.apk");
        await File.WriteAllTextAsync(corrupt, "no es un apk");
        await SeedPackageAsync(db, device.OrganizationId, corrupt, "corrupt.apk");

        Assert.Null(await new AndroidAgentUpdateService(db, _root).GetLatestAsync(device.Id));
    }

    [Fact]
    public async Task AgenteInactivoODeOtraOrganizacion_SeIgnora()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var inactive = await SeedPackageAsync(db, device.OrganizationId, AgentApk(), "agent.apk");
        inactive.Disable();
        await SeedPackageAsync(db, Guid.NewGuid(), AgentApk(), "other.apk");
        await db.SaveChangesAsync();

        Assert.Null(await new AndroidAgentUpdateService(db, _root).GetLatestAsync(device.Id));
    }

    [Fact]
    public async Task EquipoWindows_NoRecibeElAgenteAndroid()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db, DevicePlatform.Windows);
        await SeedPackageAsync(db, device.OrganizationId, AgentApk(), "agent.apk");

        Assert.Null(await new AndroidAgentUpdateService(db, _root).GetLatestAsync(device.Id));
    }

    [Fact]
    public async Task Descarga_SoloDelPaqueteDelAgente()
    {
        await using var db = Open();
        var device = await SeedDeviceAsync(db);
        var agent = await SeedPackageAsync(db, device.OrganizationId, AgentApk(), "agent.apk");
        var sample = await SeedPackageAsync(db, device.OrganizationId, SampleApk, "sample.apk");
        var service = new AndroidAgentUpdateService(db, _root);

        var path = await service.GetApkPathAsync(device.Id, agent.Id);
        Assert.NotNull(path);
        Assert.True(File.Exists(path));

        Assert.Null(await service.GetApkPathAsync(device.Id, sample.Id));
        Assert.Null(await service.GetApkPathAsync(Guid.NewGuid(), agent.Id));
    }

    private async Task<SoftwarePackage> SeedPackageAsync(
        TitanMdmDbContext db,
        Guid organizationId,
        string sourceApk,
        string fileName)
    {
        var relative = Path.Combine(Guid.NewGuid().ToString("N"), fileName);
        var target = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(sourceApk, target, overwrite: true);

        var bytes = await File.ReadAllBytesAsync(target);
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();

        var package = new SoftwarePackage(
            organizationId, fileName, "1.0", "APK", fileName, fileName,
            relative, sha, bytes.Length, null, Guid.NewGuid());
        db.SoftwarePackages.Add(package);
        await db.SaveChangesAsync();
        return package;
    }

    private static TitanMdmDbContext Open()
        => new(new DbContextOptionsBuilder<TitanMdmDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    private static async Task<Device> SeedDeviceAsync(
        TitanMdmDbContext db,
        DevicePlatform platform = DevicePlatform.Android)
    {
        var device = new Device(Guid.NewGuid(), "CK65", platform, Guid.NewGuid().ToString("N"));
        db.Devices.Add(device);
        await db.SaveChangesAsync();
        return device;
    }
}
