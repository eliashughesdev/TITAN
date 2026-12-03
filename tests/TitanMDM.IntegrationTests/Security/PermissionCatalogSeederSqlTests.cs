using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using TitanMDM.Application.Security;
using TitanMDM.Domain.Entities;
using TitanMDM.Infrastructure.Persistence;
using TitanMDM.Infrastructure.Persistence.Seed;

namespace TitanMDM.IntegrationTests.Security;

/*
 * Verifica contra SQL Server real la consolidación del catálogo RBAC:
 * una base con el modelo de permisos anterior (códigos heredados,
 * duplicados y fantasmas) se migra con el seeder y queda idéntica
 * al catálogo canónico, conservando el acceso de cada rol.
 *
 * Requiere TITAN_TEST_SQL (ver HelpdeskRoutingSqlTests). Se crea y
 * elimina una base desechable; nunca se toca la base operativa.
 */
public sealed class PermissionSqlFixture : IAsyncLifetime
{
    private const string Prefix = "TitanMDM_PermissionTests_";

    private string? _connection;

    public TitanMdmDbContext Open() =>
        new(
            new DbContextOptionsBuilder<TitanMdmDbContext>()
                .UseSqlServer(_connection!, sql => sql.EnableRetryOnFailure())
                .Options);

    public async Task InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable("TITAN_TEST_SQL");

        if (string.IsNullOrWhiteSpace(configured))
        {
            return;
        }

        _connection =
            new SqlConnectionStringBuilder(configured)
            {
                InitialCatalog = $"{Prefix}{Guid.NewGuid():N}"
            }.ConnectionString;

        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_connection is null)
        {
            return;
        }

        if (!new SqlConnectionStringBuilder(_connection).InitialCatalog.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Refusing to drop a non-test database.");
        }

        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
    }
}

public sealed class PermissionCatalogSeederSqlTests(PermissionSqlFixture fixture)
    : IClassFixture<PermissionSqlFixture>
{
    [SqlRoutingFact]
    public async Task LegacyCatalogIsMigratedIdempotentlyAndKeepsAccess()
    {
        Environment.SetEnvironmentVariable(
            "TITAN_BOOTSTRAP_PASSWORD",
            Convert.ToBase64String(Guid.NewGuid().ToByteArray()));

        Guid commonRole;
        Guid inventoryRole;
        Guid technicianRole;

        await using (var db = fixture.Open())
        {
            var organization = new Organization("TitanMDM", "TITANMDM");
            db.Organizations.Add(organization);

            // Modelo anterior: todos los códigos heredados + códigos que
            // ya eran canónicos con nombres antiguos.
            var legacyCodes =
                PermissionCatalog.LegacyMap.Keys
                    .Concat(["android.enterprise.view", "dashboard.global.view", "inventory.assets.view"])
                    .ToArray();

            var permissions =
                legacyCodes.ToDictionary(
                    code => code,
                    code => new Permission(code, "Nombre heredado", "Legacy", "Mojibake: administraciÃ³n"),
                    StringComparer.OrdinalIgnoreCase);

            db.Permissions.AddRange(permissions.Values);

            var common = new Role(organization.Id, "Usuario comun");
            var inventory = new Role(organization.Id, "Inventario");
            var technician = new Role(organization.Id, "Tecnico");
            db.Roles.AddRange(common, inventory, technician);

            await db.SaveChangesAsync();

            void Grant(Role role, params string[] codes)
            {
                foreach (var code in codes)
                {
                    db.RolePermissions.Add(new RolePermission(role.Id, permissions[code].Id));
                }
            }

            Grant(common, "helpdesk.view", "tickets.view", "tickets.create", "tickets.comment", "helpdesk.ticket.details.view");
            Grant(inventory, "inventory.manage", "inventory.catalogs.manage", "inventory.assets.view");
            Grant(technician, "helpdesk.agent.access", "helpdesk.ticket.assign", "tickets.assign", "helpdesk.workflows.manage", "automation.manage");

            await db.SaveChangesAsync();

            commonRole = common.Id;
            inventoryRole = inventory.Id;
            technicianRole = technician.Id;
        }

        await SeedAsync();

        var firstRun = await SnapshotAsync();

        // El catálogo queda exactamente igual al canónico.
        Assert.Equal(
            PermissionCatalog.All.Select(x => x.Code).Order(StringComparer.Ordinal),
            firstRun.Codes);

        // Duplicados fusionados; helpdesk.view NO concede la consola TIC.
        // requests.edit (antes tickets.create) implica requests.view.
        Assert.Equal(
            ["helpdesk.replies.edit", "helpdesk.requests.edit", "helpdesk.requests.view", "helpdesk.tickets.view"],
            firstRun.Roles[commonRole]);

        // División edit/delete conserva el acceso previo + dependencia view.
        Assert.Equal(
            [
                "inventory.assets.delete",
                "inventory.assets.view",
                "inventory.catalogs.delete",
                "inventory.catalogs.edit",
                "inventory.catalogs.view",
                "inventory.employees.delete",
                "inventory.employees.view",
                "inventory.operations.edit",
                "inventory.operations.view"
            ],
            firstRun.Roles[inventoryRole]);

        // Fantasma eliminado; automation.manage -> reglas editar/borrar.
        Assert.Equal(
            [
                "automation.rules.delete",
                "automation.rules.edit",
                "automation.rules.view",
                "helpdesk.assignment.edit",
                "helpdesk.console.view"
            ],
            firstRun.Roles[technicianRole]);

        // SuperAdmin hereda el 100 % del catálogo.
        Assert.Equal(firstRun.Codes, firstRun.SuperAdmin);

        await using (var db = fixture.Open())
        {
            // Nombres saneados desde el catálogo.
            Assert.False(await db.Permissions.AnyAsync(x => x.IsActive && x.Description!.Contains("Ã")));

            // Nada se borra: los códigos heredados siguen existiendo, inactivos.
            var legacyCount = PermissionCatalog.LegacyMap.Count;
            Assert.Equal(legacyCount, await db.Permissions.CountAsync(x => !x.IsActive));
            Assert.Equal(PermissionCatalog.All.Count + legacyCount, await db.Permissions.CountAsync());

            // Las 12 asignaciones heredadas de los roles quedan archivadas
            // (inventory.assets.view ya era canónico y no se archiva).
            Assert.Equal(12, await db.ArchivedRolePermissions.CountAsync());
            Assert.Contains(
                await db.ArchivedRolePermissions
                    .Where(x => x.PermissionCode == "inventory.catalogs.manage")
                    .Select(x => x.ReplacedBy)
                    .ToListAsync(),
                x => x == "inventory.catalogs.edit,inventory.catalogs.delete");
        }

        // Idempotencia: una segunda ejecución no cambia nada.
        await SeedAsync();

        var secondRun = await SnapshotAsync();

        Assert.Equal(firstRun.Codes, secondRun.Codes);
        Assert.Equal(firstRun.SuperAdmin, secondRun.SuperAdmin);
        Assert.Equal(firstRun.AssignmentCount, secondRun.AssignmentCount);

        foreach (var (role, codes) in firstRun.Roles)
        {
            Assert.Equal(codes, secondRun.Roles[role]);
        }

        // Un permiso retirado por el administrador no reaparece al
        // reiniciar: la traducción heredada ocurre una sola vez.
        await using (var db = fixture.Open())
        {
            var replies = await db.Permissions.SingleAsync(x => x.Code == "helpdesk.replies.edit");
            db.RolePermissions.Remove(
                await db.RolePermissions.SingleAsync(x => x.RoleId == commonRole && x.PermissionId == replies.Id));
            await db.SaveChangesAsync();
        }

        await SeedAsync();

        var thirdRun = await SnapshotAsync();
        Assert.DoesNotContain("helpdesk.replies.edit", thirdRun.Roles[commonRole]);
    }

    private async Task SeedAsync()
    {
        await using var db = fixture.Open();

        await new TitanMdmSeeder(db, new PasswordHasher<User>())
            .SeedAsync();
    }

    private async Task<Snapshot> SnapshotAsync()
    {
        await using var db = fixture.Open();

        var codes =
            await db.Permissions
                .Where(x => x.IsActive)
                .Select(x => x.Code)
                .ToListAsync();

        var assignments =
            await (
                from rp in db.RolePermissions
                join p in db.Permissions on rp.PermissionId equals p.Id
                join r in db.Roles on rp.RoleId equals r.Id
                where p.IsActive
                select new { r.Id, r.Name, p.Code })
            .ToListAsync();

        var superAdmin =
            assignments
                .Where(x => x.Name == "SuperAdmin")
                .Select(x => x.Code)
                .Order(StringComparer.Ordinal)
                .ToArray();

        return new Snapshot(
            [.. codes.Order(StringComparer.Ordinal)],
            assignments
                .GroupBy(x => x.Id)
                .ToDictionary(
                    x => x.Key,
                    x => x.Select(y => y.Code).Order(StringComparer.Ordinal).ToArray()),
            superAdmin,
            assignments.Count);
    }

    private sealed record Snapshot(
        string[] Codes,
        Dictionary<Guid, string[]> Roles,
        string[] SuperAdmin,
        int AssignmentCount);
}
