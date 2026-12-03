using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using TitanMDM.Application.Security;
using TitanMDM.Domain.Entities;
using TitanMDM.Domain.Enums;

namespace TitanMDM.Infrastructure.Persistence.Seed;

public sealed partial class TitanMdmSeeder
{
    private const string DefaultOrganizationCode =
        "TITANMDM";

    private const string DefaultOrganizationName =
        "TitanMDM";

    private const string SuperAdminRoleName =
        "SuperAdmin";

    private const string BootstrapAdminEmail =
        "superadmin@titanmdm.local";

    private readonly TitanMdmDbContext
        _dbContext;

    private readonly IPasswordHasher<User>
        _passwordHasher;

    public TitanMdmSeeder(
        TitanMdmDbContext dbContext,
        IPasswordHasher<User> passwordHasher)
    {
        _dbContext =
            dbContext
            ??
            throw new ArgumentNullException(
                nameof(dbContext));

        _passwordHasher =
            passwordHasher
            ??
            throw new ArgumentNullException(
                nameof(passwordHasher));
    }

    // ============================================================
    // SEED ENTRY POINT
    // ============================================================

    public async Task SeedAsync(
        CancellationToken cancellationToken = default)
    {
        /*
         * DatabaseBootstrapper maneja migrations.
         *
         * El Seeder Ãºnicamente garantiza datos mÃ­nimos,
         * permisos, break-glass y reconciliaciÃ³n de scopes.
         */

        var organization =
            await EnsureOrganizationAsync(
                cancellationToken);

        /*
         * ========================================================
         * HELPDESK ENTERPRISE DEFAULT CATALOG
         * ========================================================
         *
         * Catálogo empresarial inicial de Mesa de Ayuda.
         *
         * Es idempotente:
         * - no duplica grupos;
         * - no pisa categorías configuradas manualmente;
         * - solo inicializa grupos inexistentes o vacíos.
         */

        var permissions =
            await EnsurePermissionsAsync(
                cancellationToken);

        var superAdminRole =
            await EnsureSuperAdminRoleAsync(
                organization,
                cancellationToken);

        await EnsureSuperAdminPermissionsAsync(
            permissions,
            cancellationToken);

        var bootstrapAdministrator =
            await EnsureBootstrapAdministratorAsync(
                organization,
                cancellationToken);

        await EnsureSuperAdminRoleAssignmentAsync(
            bootstrapAdministrator,
            superAdminRole,
            cancellationToken);

        /*
         * IMPORTANTE
         *
         * Ya no otorgamos Organization Scope solamente al
         * usuario bootstrap.
         *
         * Reconciliamos TODOS los SuperAdmin activos.
         */
        await EnsureSystemSuperAdminScopesAsync(
            cancellationToken);

        /*
         * Habilitamos el asistente Titan para los SuperAdmin
         * activos de forma idempotente. No re-habilita filas
         * revocadas manualmente (se respeta la decisión del
         * administrador).
         */
        await EnsureSuperAdminAssistantAccessAsync(
            cancellationToken);
    }

    // ============================================================
    // ORGANIZATION
    // ============================================================

    private async Task<Organization>
        EnsureOrganizationAsync(
            CancellationToken cancellationToken)
    {
        var organization =
            await _dbContext
                .Organizations
                .FirstOrDefaultAsync(
                    x =>
                        x.Code ==
                            DefaultOrganizationCode,
                    cancellationToken);

        if (organization is not null)
        {
            return organization;
        }

        organization =
            new Organization(
                DefaultOrganizationName,
                DefaultOrganizationCode);

        organization.UpdateInformation(
            DefaultOrganizationName,
            "Plataforma empresarial de administración y seguridad de dispositivos.",
            null,
            "Dominican Republic",
            "America/Santo_Domingo");

        _dbContext
            .Organizations
            .Add(
                organization);

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);

        return organization;
    }

    // ============================================================
    // PERMISSIONS: SINCRONIZACIÓN IDEMPOTENTE CON EL CATÁLOGO
    // ============================================================

    /*
     * PermissionCatalog es la única fuente de verdad. En cada
     * arranque se reconcilia la tabla Permissions con él:
     *
     *  1. Inserta los permisos canónicos que falten y actualiza
     *     nombre, módulo y descripción de los existentes.
     *  2. Migra las asignaciones de códigos heredados a sus
     *     equivalentes canónicos (PermissionCatalog.LegacyMap) y
     *     completa la dependencia edit/delete → view.
     *  3. Desactiva (sin borrar) los permisos que ya no están en el
     *     catálogo; las asignaciones heredadas quedan archivadas en
     *     ArchivedRolePermissions. Nada se elimina de la base.
     *
     * Todo ocurre en una transacción. Ejecutarlo de nuevo sobre una
     * base ya sincronizada no produce cambios.
     */
    private async Task<List<Permission>>
        EnsurePermissionsAsync(
            CancellationToken cancellationToken)
    {
        var strategy =
            _dbContext.Database
                .CreateExecutionStrategy();

        return await strategy.ExecuteAsync(
            async () =>
            {
                _dbContext.ChangeTracker.Clear();

                await using var transaction =
                    await _dbContext.Database
                        .BeginTransactionAsync(
                            cancellationToken);

                var permissions =
                    await SynchronizePermissionCatalogAsync(
                        cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return permissions;
            });
    }

    private async Task<List<Permission>>
        SynchronizePermissionCatalogAsync(
            CancellationToken cancellationToken)
    {
        var existing =
            await _dbContext
                .Permissions
                .ToListAsync(
                    cancellationToken);

        var byCode =
            existing
                .GroupBy(
                    x => x.Code,
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    x => x.Key,
                    x => x.First(),
                    StringComparer.OrdinalIgnoreCase);

        // 1. Upsert de permisos canónicos.
        var canonical =
            new List<Permission>();

        foreach (
            var definition
            in PermissionCatalog.All)
        {
            if (
                byCode.TryGetValue(
                    definition.Code,
                    out var permission))
            {
                if (
                    permission.Name != definition.Name
                    ||
                    permission.Module != definition.ModuleCode
                    ||
                    permission.Description != definition.Description)
                {
                    permission.Update(
                        definition.Name,
                        definition.ModuleCode,
                        definition.Description);
                }

                if (!permission.IsActive)
                {
                    permission.Activate();
                }
            }
            else
            {
                permission =
                    new Permission(
                        definition.Code,
                        definition.Name,
                        definition.ModuleCode,
                        definition.Description);

                _dbContext
                    .Permissions
                    .Add(
                        permission);

                byCode[definition.Code] =
                    permission;
            }

            canonical.Add(
                permission);
        }

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);

        // 2. Migración NO destructiva de asignaciones heredadas.
        //
        //    Por cada rol que aún conserva asignaciones de códigos
        //    fuera del catálogo:
        //      a) se conceden los equivalentes canónicos (más la
        //         dependencia edit/delete → view);
        //      b) la asignación heredada se copia a
        //         ArchivedRolePermissions (historial reversible) y se
        //         retira de RolePermissions para que no se traduzca
        //         de nuevo en cada arranque.
        //
        //    Los roles que ya están en el modelo canónico no se tocan:
        //    se respetan los ajustes posteriores del administrador.
        var codeById =
            byCode.Values
                .ToDictionary(
                    x => x.Id,
                    x => x.Code);

        var assignments =
            await _dbContext
                .RolePermissions
                .ToListAsync(
                    cancellationToken);

        var archivedKeys =
            (
                await _dbContext
                    .ArchivedRolePermissions
                    .Select(
                        x => new { x.RoleId, x.PermissionId })
                    .ToListAsync(
                        cancellationToken)
            )
            .Select(
                x => (x.RoleId, x.PermissionId))
            .ToHashSet();

        foreach (
            var role
            in assignments.GroupBy(
                x => x.RoleId))
        {
            var legacy =
                role
                    .Where(
                        x =>
                            codeById.TryGetValue(
                                x.PermissionId,
                                out var code)
                            &&
                            !PermissionCatalog.IsDefined(
                                code))
                    .ToList();

            if (legacy.Count == 0)
            {
                continue;
            }

            var held =
                role
                    .Select(
                        x =>
                            codeById.GetValueOrDefault(
                                x.PermissionId))
                    .OfType<string>()
                    .ToHashSet(
                        StringComparer.OrdinalIgnoreCase);

            foreach (
                var code
                in PermissionCatalog.TranslateLegacy(
                    held))
            {
                if (held.Contains(code))
                {
                    continue;
                }

                _dbContext
                    .RolePermissions
                    .Add(
                        new RolePermission(
                            role.Key,
                            byCode[code].Id));
            }

            foreach (
                var assignment
                in legacy)
            {
                var code =
                    codeById[assignment.PermissionId];

                if (
                    archivedKeys.Add(
                        (assignment.RoleId, assignment.PermissionId)))
                {
                    _dbContext
                        .ArchivedRolePermissions
                        .Add(
                            new ArchivedRolePermission(
                                assignment.RoleId,
                                assignment.PermissionId,
                                code,
                                assignment.GrantedAtUtc,
                                string.Join(
                                    ",",
                                    PermissionCatalog.LegacyMap
                                        .GetValueOrDefault(
                                            code,
                                            []))));
                }

                _dbContext
                    .RolePermissions
                    .Remove(
                        assignment);
            }
        }

        // 3. Los permisos fuera del catálogo (duplicados y fantasmas)
        //    se DESACTIVAN, no se borran: dejan de emitirse en tokens
        //    y de mostrarse, pero el registro histórico permanece.
        foreach (
            var permission
            in existing.Where(
                x =>
                    x.IsActive
                    &&
                    !PermissionCatalog.IsDefined(
                        x.Code)))
        {
            permission.Deactivate();
        }

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);

        return canonical;
    }

    // ============================================================
    // SUPERADMIN ROLE
    // ============================================================

    private async Task<Role>
        EnsureSuperAdminRoleAsync(
            Organization organization,
            CancellationToken cancellationToken)
    {
        var role =
            await _dbContext
                .Roles
                .FirstOrDefaultAsync(
                    x =>
                        x.OrganizationId ==
                            organization.Id
                        &&
                        x.Name ==
                            SuperAdminRoleName,
                    cancellationToken);

        if (role is not null)
        {
            return role;
        }

        role =
            new Role(
                organization.Id,
                SuperAdminRoleName);

        role.SetDescription(
            "Administrador principal con acceso total a TitanMDM.");

        role.MarkAsSystemRole();

        _dbContext
            .Roles
            .Add(
                role);

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);

        return role;
    }

    // ============================================================
    // SUPERADMIN PERMISSIONS
    // ============================================================

    private async Task
        EnsureSuperAdminPermissionsAsync(
            IReadOnlyCollection<Permission> permissions,
            CancellationToken cancellationToken)
    {
        /*
         * Todos los roles activos llamados SuperAdmin (en cualquier variante)
         * reciben todos los permisos activos.
         *
         * Esto mantiene soporte para futuras organizaciones.
         */

        // Cualquier rol activo llamado SuperAdmin, sin importar
        // mayúsculas, espacios o guiones ("Super Admin", "super_admin").
        var adminRoleIds =
            (
                await _dbContext
                    .Roles
                    .Where(
                        x =>
                            x.IsActive)
                    .Select(
                        x =>
                            new { x.Id, x.Name })
                    .ToListAsync(
                        cancellationToken)
            )
            .Where(
                x =>
                    PermissionCatalog.IsSuperAdminRole(
                        x.Name))
            .Select(
                x =>
                    x.Id)
            .ToArray();

        if (
            adminRoleIds.Length ==
                0)
        {
            return;
        }

        foreach (
            var roleId
            in adminRoleIds)
        {
            var assignedPermissionIds =
                (
                    await _dbContext
                        .RolePermissions
                        .Where(
                            x =>
                                x.RoleId ==
                                    roleId)
                        .Select(
                            x =>
                                x.PermissionId)
                        .ToListAsync(
                            cancellationToken)
                )
                .ToHashSet();

            foreach (
                var permission
                in permissions.Where(
                    x =>
                        x.IsActive))
            {
                if (
                    assignedPermissionIds.Contains(
                        permission.Id))
                {
                    continue;
                }

                _dbContext
                    .RolePermissions
                    .Add(
                        new RolePermission(
                            roleId,
                            permission.Id));

                assignedPermissionIds.Add(
                    permission.Id);
            }
        }

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);
    }

    // ============================================================
    // BOOTSTRAP ADMINISTRATOR / BREAK-GLASS
    // ============================================================

    private async Task<User>
        EnsureBootstrapAdministratorAsync(
            Organization organization,
            CancellationToken cancellationToken)
    {
        var user =
            await _dbContext
                .Users
                .FirstOrDefaultAsync(
                    x =>
                        x.OrganizationId ==
                            organization.Id
                        &&
                        x.Email ==
                            BootstrapAdminEmail,
                    cancellationToken);

        if (user is not null)
        {
            return user;
        }

        var password =
            Environment
                .GetEnvironmentVariable(
                    "TITAN_BOOTSTRAP_PASSWORD");

        if (
            string.IsNullOrWhiteSpace(
                password)
            ||
            password.Length <
                12)
        {
            throw new InvalidOperationException(
                "Primera instalaciÃ³n: configura TITAN_BOOTSTRAP_PASSWORD " +
                "con al menos 12 caracteres. Las instalaciones con el " +
                "administrador existente no necesitan esta variable.");
        }

        user =
            new User(
                organization.Id,
                "Titan",
                "Administrator",
                BootstrapAdminEmail);

        user.SetPasswordHash(
            _passwordHasher
                .HashPassword(
                    user,
                    password));

        _dbContext
            .Users
            .Add(
                user);

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);

        return user;
    }

    // ============================================================
    // BOOTSTRAP SUPERADMIN ROLE ASSIGNMENT
    // ============================================================

    private async Task
        EnsureSuperAdminRoleAssignmentAsync(
            User user,
            Role role,
            CancellationToken cancellationToken)
    {
        var assigned =
            await _dbContext
                .UserRoles
                .AnyAsync(
                    x =>
                        x.UserId ==
                            user.Id
                        &&
                        x.RoleId ==
                            role.Id,
                    cancellationToken);

        if (assigned)
        {
            return;
        }

        _dbContext
            .UserRoles
            .Add(
                new UserRole(
                    user.Id,
                    role.Id,
                    null));

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);
    }

    // ============================================================
    // SUPERADMIN ORGANIZATION SCOPE RECONCILIATION
    // ============================================================

    private async Task
        EnsureSystemSuperAdminScopesAsync(
            CancellationToken cancellationToken)
    {
        /*
         * ========================================================
         * REGLA DE SEGURIDAD
         * ========================================================
         *
         * Todo usuario:
         *
         *   - activo;
         *   - con rol SuperAdmin activo;
         *   - con rol de sistema;
         *   - perteneciente a la misma organizaciÃ³n del rol;
         *
         * obtiene explÃ­citamente:
         *
         * AuthorizationScopeType.Organization
         *
         * NO hay bypass en Controllers.
         * NO hay bypass por email.
         * NO hay bypass dentro del AuthorizationHandler.
         *
         * El acceso global se representa mediante un registro
         * persistido en UserScopeGrants.
         *
         * Esto corrige usuarios corporativos como:
         *
         * esosa@cesariglesias.com.do
         *
         * que tienen SuperAdmin + permisos, pero anteriormente
         * no recibÃ­an Organization Scope.
         * ========================================================
         */

        var superAdmins =
            await (
                from userRole
                    in _dbContext
                        .UserRoles
                        .AsNoTracking()

                join user
                    in _dbContext
                        .Users
                        .AsNoTracking()

                    on userRole.UserId
                    equals user.Id

                join role
                    in _dbContext
                        .Roles
                        .AsNoTracking()

                    on userRole.RoleId
                    equals role.Id

                where
                    user.IsActive
                    &&
                    role.IsActive
                    &&
                    role.IsSystemRole
                    &&
                    role.Name ==
                        SuperAdminRoleName
                    &&
                    role.OrganizationId ==
                        user.OrganizationId

                select new
                {
                    UserId =
                        user.Id,

                    OrganizationId =
                        user.OrganizationId
                }
            )
            .Distinct()
            .ToArrayAsync(
                cancellationToken);

        if (
            superAdmins.Length ==
                0)
        {
            return;
        }

        var superAdminUserIds =
            superAdmins
                .Select(
                    x =>
                        x.UserId)
                .Distinct()
                .ToArray();

        /*
         * Consultamos Ãºnicamente los Organization Scope existentes
         * para los SuperAdmin detectados.
         */

        var existingScopes =
            await _dbContext
                .UserScopeGrants
                .AsNoTracking()
                .Where(
                    x =>
                        superAdminUserIds.Contains(
                            x.UserId)
                        &&
                        x.ScopeType ==
                            AuthorizationScopeType
                                .Organization)
                .Select(
                    x =>
                        new
                        {
                            x.UserId,
                            x.OrganizationId,
                            x.ScopeId
                        })
                .ToArrayAsync(
                    cancellationToken);

        var existingScopeKeys =
            existingScopes
                .Select(
                    x =>
                        (
                            x.UserId,
                            x.OrganizationId,
                            x.ScopeId
                        ))
                .ToHashSet();

        var changes =
            0;

        foreach (
            var superAdmin
            in superAdmins)
        {
            /*
             * Para Organization Scope:
             *
             * OrganizationId = organizaciÃ³n del usuario.
             * ScopeId        = misma organizaciÃ³n.
             */

            var key =
                (
                    superAdmin.UserId,
                    superAdmin.OrganizationId,
                    superAdmin.OrganizationId
                );

            if (
                existingScopeKeys.Contains(
                    key))
            {
                continue;
            }

            _dbContext
                .UserScopeGrants
                .Add(
                    new UserScopeGrant(
                        superAdmin.OrganizationId,
                        superAdmin.UserId,
                        AuthorizationScopeType
                            .Organization,
                        superAdmin.OrganizationId,
                        null));

            existingScopeKeys.Add(
                key);

            changes++;
        }

        if (
            changes ==
                0)
        {
            return;
        }

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);
    }

    // ============================================================
    // SUPERADMIN TITAN ASSISTANT ACCESS
    // ============================================================

    private async Task
        EnsureSuperAdminAssistantAccessAsync(
            CancellationToken cancellationToken)
    {
        /*
         * Todo SuperAdmin activo recibe acceso al asistente
         * Titan. Sólo se crea el registro cuando no existe:
         * una revocación manual del administrador se respeta.
         */

        var superAdmins =
            await (
                from userRole
                    in _dbContext
                        .UserRoles
                        .AsNoTracking()

                join user
                    in _dbContext
                        .Users
                        .AsNoTracking()

                    on userRole.UserId
                    equals user.Id

                join role
                    in _dbContext
                        .Roles
                        .AsNoTracking()

                    on userRole.RoleId
                    equals role.Id

                where
                    user.IsActive
                    &&
                    role.IsActive
                    &&
                    role.IsSystemRole
                    &&
                    role.Name ==
                        SuperAdminRoleName
                    &&
                    role.OrganizationId ==
                        user.OrganizationId

                select new
                {
                    UserId =
                        user.Id,

                    OrganizationId =
                        user.OrganizationId
                }
            )
            .Distinct()
            .ToArrayAsync(
                cancellationToken);

        if (
            superAdmins.Length ==
                0)
        {
            return;
        }

        var superAdminUserIds =
            superAdmins
                .Select(
                    x =>
                        x.UserId)
                .Distinct()
                .ToArray();

        var existing =
            await _dbContext
                .HelpdeskAssistantAccess
                .AsNoTracking()
                .Where(
                    x =>
                        superAdminUserIds.Contains(
                            x.UserId))
                .Select(
                    x =>
                        new
                        {
                            x.UserId,
                            x.OrganizationId
                        })
                .ToArrayAsync(
                    cancellationToken);

        var existingKeys =
            existing
                .Select(
                    x =>
                        (
                            x.UserId,
                            x.OrganizationId
                        ))
                .ToHashSet();

        var changes =
            0;

        foreach (
            var superAdmin
            in superAdmins)
        {
            var key =
                (
                    superAdmin.UserId,
                    superAdmin.OrganizationId
                );

            if (
                existingKeys.Contains(
                    key))
            {
                continue;
            }

            _dbContext
                .HelpdeskAssistantAccess
                .Add(
                    new HelpdeskAssistantAccess(
                        superAdmin.OrganizationId,
                        superAdmin.UserId,
                        superAdmin.UserId));

            existingKeys.Add(
                key);

            changes++;
        }

        if (
            changes ==
                0)
        {
            return;
        }

        await _dbContext
            .SaveChangesAsync(
                cancellationToken);
    }
}


