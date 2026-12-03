using System.Text;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

using TitanMDM.Api.Inventory;
using TitanMDM.Infrastructure.Persistence;
using TitanMDM.Infrastructure.Persistence.Bootstrap;

namespace TitanMDM.IntegrationTests.Security.Hardening;

public sealed class PreMigrationBackupTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 3, 14, 5, 9, TimeSpan.Zero);

    [Fact]
    public void Builds_copy_only_backup_to_default_directory()
    {
        var sql = PreMigrationBackup.BuildCommand("TitanMDM", null, Now);

        Assert.Equal(
            "BACKUP DATABASE [TitanMDM] TO DISK = N'TitanMDM_premigrate_20261203_140509.bak' " +
            "WITH COPY_ONLY, INIT, CHECKSUM, STATS = 25",
            sql);
    }

    [Fact]
    public void Uses_configured_directory()
    {
        var sql = PreMigrationBackup.BuildCommand("TitanMDM", @"D:\Backups", Now);

        Assert.Contains(@"N'D:\Backups\TitanMDM_premigrate_20261203_140509.bak'", sql);
    }

    [Fact]
    public void Never_issues_destructive_statements()
    {
        var sql = PreMigrationBackup.BuildCommand("TitanMDM", null, Now).ToUpperInvariant();

        foreach (var keyword in new[] { "DROP", "DELETE", "TRUNCATE", "UPDATE", "RESTORE", "ALTER" })
        {
            Assert.DoesNotContain(keyword, sql);
        }

        Assert.Contains("COPY_ONLY", sql);
    }

    [Fact]
    public void Escapes_identifier_and_path_to_prevent_injection()
    {
        var sql =
            PreMigrationBackup.BuildCommand(
                "Ti]tan'; DROP TABLE Users;--",
                @"C:\x'; DROP TABLE Users;--",
                Now);

        Assert.StartsWith("BACKUP DATABASE [Ti]]tan'; DROP TABLE Users;--] TO DISK = N'", sql);
        Assert.Contains(@"C:\x''; DROP TABLE Users;--", sql);

        // El nombre de archivo se sanea: solo letras, digitos, '_' y '-'.
        Assert.Contains("Ti_tan___DROP_TABLE_Users_--_premigrate_", sql);
    }

    [Fact]
    public void Backup_is_enabled_by_default_but_not_required()
    {
        var options = new DatabaseOptions();

        Assert.True(options.BackupBeforeMigrate);
        Assert.False(options.RequireBackupBeforeMigrate);
        Assert.True(options.AutoMigrate);
        Assert.True(options.SeedOnStartup);
    }
}

public sealed class InventoryRequestBodyTests
{
    [Fact]
    public async Task Ascii_json_is_forwarded_byte_for_byte()
    {
        const string json = "{\"assetTag\":\"HH-01\",\"qty\":2}";

        var bytes =
            await InventoryRequestBody.ReadLegacyBytesAsync(
                new MemoryStream(Encoding.UTF8.GetBytes(json)),
                CancellationToken.None);

        Assert.Equal(Encoding.UTF8.GetBytes(json), bytes);
    }

    [Fact]
    public async Task Preserves_historical_one_byte_per_char_conversion()
    {
        // Caracterizacion: el reenvio historico convierte cada caracter a un
        // byte (Latin-1). Se conserva para no cambiar lo que recibe el Edge.
        var bytes =
            await InventoryRequestBody.ReadLegacyBytesAsync(
                new MemoryStream(Encoding.UTF8.GetBytes("ñ")),
                CancellationToken.None);

        Assert.Equal(new byte[] { 0xF1 }, bytes);
    }

    [Fact]
    public async Task Does_not_close_the_request_stream()
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes("{}"));

        await InventoryRequestBody.ReadLegacyBytesAsync(stream, CancellationToken.None);

        Assert.True(stream.CanRead);
    }
}

public sealed class DataProtectionDpapiCompatibilityTests : IDisposable
{
    private readonly DirectoryInfo _keyRing =
        Directory.CreateTempSubdirectory("titan-dp-");

    [Fact]
    public void Payloads_protected_with_existing_plain_keys_remain_readable_after_enabling_dpapi()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // 1) Estado actual de produccion: claves en disco sin cifrar.
        var protectedPayload =
            CreateProtector(dpapi: false).Protect("sesion-entra-existente");

        var plainKey = Assert.Single(_keyRing.GetFiles("key-*.xml"));
        Assert.DoesNotContain("encryptedSecret", File.ReadAllText(plainKey.FullName));

        // 2) Nueva version con DPAPI: lo existente se sigue leyendo.
        var upgraded = CreateProtector(dpapi: true);

        Assert.Equal("sesion-entra-existente", upgraded.Unprotect(protectedPayload));
    }

    [Fact]
    public void New_keys_are_encrypted_at_rest_with_dpapi()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var protector = CreateProtector(dpapi: true);

        Assert.Equal("x", protector.Unprotect(protector.Protect("x")));

        var key = Assert.Single(_keyRing.GetFiles("key-*.xml"));
        Assert.Contains("encryptedSecret", File.ReadAllText(key.FullName));
    }

    private IDataProtector CreateProtector(bool dpapi)
    {
        var services = new ServiceCollection();

        var builder =
            services
                .AddDataProtection()
                .SetApplicationName("TitanMDM")
                .PersistKeysToFileSystem(_keyRing);

        if (dpapi && OperatingSystem.IsWindows())
        {
            builder.ProtectKeysWithDpapi(protectToLocalMachine: true);
        }

        return services
            .BuildServiceProvider()
            .GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("TitanMDM.Tests");
    }

    public void Dispose()
    {
        try
        {
            _keyRing.Delete(recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
