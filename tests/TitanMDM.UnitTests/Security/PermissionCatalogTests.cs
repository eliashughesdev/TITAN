using System.Reflection;
using System.Text.RegularExpressions;

using TitanMDM.Application.Automation;
using TitanMDM.Application.Security;

namespace TitanMDM.UnitTests.Security;

public sealed class PermissionCatalogTests
{
    private static readonly Regex Convention =
        new(
            "^[a-z][a-z0-9-]*\\.[a-z][a-z0-9-]*\\.(view|edit|delete)$",
            RegexOptions.CultureInvariant);

    [Fact]
    public void EveryCodeFollowsModuleResourceActionConvention()
    {
        var invalid =
            PermissionCatalog.All
                .Where(x => !Convention.IsMatch(x.Code))
                .Select(x => x.Code)
                .ToArray();

        Assert.Empty(invalid);
    }

    [Fact]
    public void CodesAreUnique()
    {
        var duplicates =
            PermissionCatalog.All
                .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
                .Where(x => x.Count() > 1)
                .Select(x => x.Key)
                .ToArray();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void CodesFitDatabaseColumns()
    {
        Assert.All(
            PermissionCatalog.All,
            x =>
            {
                Assert.True(x.Code.Length <= 150, x.Code);
                Assert.True(x.Name.Length <= 150, x.Name);
                Assert.True(x.ModuleCode.Length <= 100, x.ModuleCode);
                Assert.True(x.Description.Length <= 500, x.Code);
            });
    }

    [Fact]
    public void LegacyMapPointsOnlyToCanonicalCodes()
    {
        foreach (var (legacy, targets) in PermissionCatalog.LegacyMap)
        {
            Assert.False(
                PermissionCatalog.IsDefined(legacy),
                $"'{legacy}' no puede ser heredado y canónico a la vez.");

            Assert.All(
                targets,
                target => Assert.True(PermissionCatalog.IsDefined(target), target));
        }
    }

    [Fact]
    public void TypedConstantsExistInCatalog()
    {
        var constants =
            typeof(PermissionCodes)
                .GetNestedTypes()
                .Append(typeof(AutomationPermissions))
                .SelectMany(
                    type =>
                        type.GetFields(BindingFlags.Public | BindingFlags.Static)
                            .Where(field => field.IsLiteral && field.FieldType == typeof(string)))
                .Select(field => (string)field.GetRawConstantValue()!)
                .ToArray();

        Assert.NotEmpty(constants);

        Assert.All(
            constants,
            code => Assert.True(PermissionCatalog.IsDefined(code), code));
    }

    [Fact]
    public void EditAndDeleteImplyViewOfSameResource()
    {
        var normalized =
            PermissionCatalog.Normalize(
                ["inventory.assets.delete", "devices.commands.edit"]);

        Assert.Contains("inventory.assets.view", normalized);
        Assert.Contains("inventory.assets.delete", normalized);

        // Un recurso sin acción "view" no recibe dependencia.
        Assert.Equal(3, normalized.Count);
    }

    [Fact]
    public void NormalizeDropsUnknownCodes()
    {
        var normalized =
            PermissionCatalog.Normalize(
                ["tickets.view", "does.not.exist"]);

        Assert.Empty(normalized);
    }

    [Fact]
    public void DuplicatedLegacyCodesCollapseIntoOneCanonicalCode()
    {
        var translated =
            PermissionCatalog.TranslateLegacy(
                ["tickets.view", "helpdesk.ticket.details.view", "helpdesk.view"]);

        Assert.Equal(["helpdesk.tickets.view"], translated);
    }

    [Fact]
    public void SplitLegacyCodesKeepPreviousAccess()
    {
        var translated =
            PermissionCatalog.TranslateLegacy(
                ["inventory.catalogs.manage"]);

        Assert.Equal(
            new[]
            {
                "inventory.catalogs.delete",
                "inventory.catalogs.edit",
                "inventory.catalogs.view"
            },
            translated.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void PhantomLegacyCodesAreRemoved()
    {
        Assert.Empty(
            PermissionCatalog.TranslateLegacy(
                ["helpdesk.workflows.manage", "helpdesk.ai.use", "devices.create"]));
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("superadmin")]
    [InlineData("Super Admin")]
    [InlineData(" super_admin ")]
    [InlineData("SUPER-ADMIN")]
    public void SuperAdminVariantsReceiveTheWholeCatalog(string role)
    {
        Assert.True(PermissionCatalog.IsSuperAdminRole(role));

        var effective =
            PermissionCatalog.EffectivePermissions([role], []);

        Assert.Equal(PermissionCatalog.All.Count, effective.Length);
        Assert.Contains("settings.roles.edit", effective);
        Assert.Contains("devices.inventory.view", effective);
    }

    [Theory]
    [InlineData("Super Administrador")]
    [InlineData("TIC Cisa")]
    [InlineData("Admin")]
    [InlineData(null)]
    public void OtherRolesAreNotSuperAdmin(string? role)
    {
        Assert.False(PermissionCatalog.IsSuperAdminRole(role));
    }

    [Fact]
    public void RegularUsersKeepTheirTranslatedPermissions()
    {
        // Tokens/BD aún con códigos heredados: se traducen, no se pierden.
        var effective =
            PermissionCatalog.EffectivePermissions(
                ["TIC Cisa"],
                ["devices.view", "tickets.comment", "settings.general.view"]);

        Assert.Equal(
            ["devices.inventory.view", "helpdesk.replies.edit", "settings.general.view"],
            effective);
    }

    /*
     * El frontend usa una copia generada del catálogo (para traducir
     * códigos heredados y conceder todo a SuperAdmin aunque el backend
     * en ejecución sea de una versión anterior). Este test garantiza que
     * la copia no se desincronice. Para regenerarla:
     *
     *   $env:TITAN_UPDATE_FRONTEND_CATALOG = "1"
     *   dotnet test tests/TitanMDM.UnitTests --filter FrontendCatalogMirror
     */
    [Fact]
    public void FrontendCatalogMirrorIsInSync()
    {
        var path =
            Path.Combine(
                RepositoryRoot(),
                "src", "frontend", "titanmdm-web", "src", "auth", "permissionCatalog.generated.ts");

        var expected = RenderFrontendCatalog();

        if (Environment.GetEnvironmentVariable("TITAN_UPDATE_FRONTEND_CATALOG") == "1")
        {
            File.WriteAllText(path, expected);
        }

        Assert.True(File.Exists(path), path);
        Assert.Equal(expected, File.ReadAllText(path).Replace("\r\n", "\n"));
    }

    private static string RenderFrontendCatalog()
    {
        static string Quote(string value) => $"'{value}'";

        var builder = new System.Text.StringBuilder();

        builder.Append("/*\n");
        builder.Append(" * ARCHIVO GENERADO desde PermissionCatalog.cs. No editar a mano.\n");
        builder.Append(" * Regenerar: TITAN_UPDATE_FRONTEND_CATALOG=1 dotnet test tests/TitanMDM.UnitTests --filter FrontendCatalogMirror\n");
        builder.Append(" */\n\n");

        builder.Append("export const ALL_PERMISSION_CODES: readonly string[] = [\n");
        foreach (var definition in PermissionCatalog.All)
        {
            builder.Append($"  {Quote(definition.Code)},\n");
        }
        builder.Append("]\n\n");

        builder.Append("export const LEGACY_PERMISSION_MAP: Readonly<Record<string, readonly string[]>> = {\n");
        foreach (var (legacy, targets) in PermissionCatalog.LegacyMap.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            builder.Append($"  {Quote(legacy)}: [{string.Join(", ", targets.Select(Quote))}],\n");
        }
        builder.Append("}\n\n");

        builder.Append("export const IMPLIED_VIEW: Readonly<Record<string, string>> = {\n");
        foreach (var definition in PermissionCatalog.All)
        {
            if (PermissionCatalog.ImpliedView(definition.Code) is { } view)
            {
                builder.Append($"  {Quote(definition.Code)}: {Quote(view)},\n");
            }
        }
        builder.Append("}\n");

        return builder.ToString();
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TitanMDM.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    [Fact]
    public void LegacyAgentAccessIsNotMergedWithTicketView()
    {
        // helpdesk.view lo tenían usuarios comunes; fusionarlo con la
        // consola TIC concedería acceso de técnico.
        var translated =
            PermissionCatalog.TranslateLegacy(["helpdesk.view"]);

        Assert.DoesNotContain("helpdesk.console.view", translated);
    }
}
