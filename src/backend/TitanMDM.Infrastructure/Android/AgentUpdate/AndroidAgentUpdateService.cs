using System.Collections.Concurrent;

using Microsoft.EntityFrameworkCore;

using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Android.Apk;
using TitanMDM.Infrastructure.Applications;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.Infrastructure.Android.AgentUpdate;

/// <summary>Agente Android publicado en el Catálogo para actualización OTA.</summary>
public sealed record AndroidAgentUpdateInfo(
    Guid PackageId,
    string PackageName,
    long VersionCode,
    string? VersionName,
    string Sha256,
    long SizeBytes,
    string DownloadUrl);

/// <summary>
/// Actualización remota (OTA) del agente TitanMDM sin USB/ADB.
///
/// Publicar una versión = subir el APK del agente al Catálogo
/// (Android › Aplicaciones). Los equipos preguntan periódicamente
/// por la versión más alta de com.titanmdm.agent de su organización
/// y, si es mayor que la instalada, la descargan (SHA-256) y la
/// instalan en silencio como Device Owner. Android solo acepta la
/// actualización si está firmada con el mismo certificado.
///
/// El paquete y la versión se leen del propio APK (sin cambios de
/// esquema en la base de datos).
/// </summary>
public sealed class AndroidAgentUpdateService
{
    public const string AgentPackageName = "com.titanmdm.agent";

    private static readonly ConcurrentDictionary<string, ApkManifestInfo?> ManifestCache = new();

    private readonly TitanMdmDbContext _db;
    private readonly string? _storageRoot;

    public AndroidAgentUpdateService(TitanMdmDbContext db)
        : this(db, null)
    {
    }

    public AndroidAgentUpdateService(TitanMdmDbContext db, string? storageRoot)
    {
        _db = db;
        _storageRoot = storageRoot;
    }

    public async Task<AndroidAgentUpdateInfo?> GetLatestAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        var organizationId = await AndroidOrganizationAsync(deviceId, cancellationToken);
        if (organizationId is null)
        {
            return null;
        }

        var packages = await _db.SoftwarePackages
            .AsNoTracking()
            .Where(x =>
                x.OrganizationId == organizationId.Value &&
                x.IsActive &&
                x.PackageType == "APK")
            .ToListAsync(cancellationToken);

        AndroidAgentUpdateInfo? best = null;
        foreach (var package in packages)
        {
            var manifest = ReadManifest(FullPath(package.RelativePath));
            if (manifest is null ||
                !string.Equals(manifest.PackageName, AgentPackageName, StringComparison.Ordinal))
            {
                continue;
            }

            if (best is null || manifest.VersionCode > best.VersionCode)
            {
                best = new AndroidAgentUpdateInfo(
                    package.Id,
                    manifest.PackageName,
                    manifest.VersionCode,
                    manifest.VersionName,
                    package.Sha256,
                    package.SizeBytes,
                    $"/api/device/agent-update/{package.Id:D}/apk");
            }
        }

        return best;
    }

    /// <summary>
    /// Ruta del APK solo si el paquete es el agente de la organización del
    /// equipo: un agente autenticado no puede descargar otros paquetes.
    /// </summary>
    public async Task<string?> GetApkPathAsync(
        Guid deviceId,
        Guid packageId,
        CancellationToken cancellationToken = default)
    {
        var organizationId = await AndroidOrganizationAsync(deviceId, cancellationToken);
        if (organizationId is null || packageId == Guid.Empty)
        {
            return null;
        }

        var package = await _db.SoftwarePackages
            .AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.Id == packageId &&
                x.OrganizationId == organizationId.Value &&
                x.IsActive &&
                x.PackageType == "APK",
                cancellationToken);

        if (package is null)
        {
            return null;
        }

        var path = FullPath(package.RelativePath);
        var manifest = ReadManifest(path);
        return manifest is not null &&
               string.Equals(manifest.PackageName, AgentPackageName, StringComparison.Ordinal)
            ? path
            : null;
    }

    private async Task<Guid?> AndroidOrganizationAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        if (deviceId == Guid.Empty)
        {
            return null;
        }

        var device = await _db.Devices
            .AsNoTracking()
            .Where(x => x.Id == deviceId && !x.IsDeleted)
            .Select(x => new { x.OrganizationId, x.Platform })
            .SingleOrDefaultAsync(cancellationToken);

        return device is { Platform: DevicePlatform.Android } ? device.OrganizationId : null;
    }

    private string FullPath(string relativePath)
        => SoftwarePackageStorage.GetFullPath(_storageRoot ?? SoftwarePackageStorage.Root, relativePath);

    /// <summary>Manifiesto del APK (en caché por ruta, tamaño y fecha).</summary>
    private static ApkManifestInfo? ReadManifest(string path)
    {
        FileInfo file;
        try
        {
            file = new FileInfo(path);
            if (!file.Exists)
            {
                return null;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        var key = $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";
        return ManifestCache.GetOrAdd(key, _ =>
        {
            try
            {
                return ApkInspector.ReadManifest(file.FullName);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return null;
            }
        });
    }
}
