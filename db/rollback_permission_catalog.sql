/*
 * Reversión de la consolidación del catálogo RBAC (PermissionCatalog).
 *
 * La sincronización del seeder NO borra datos:
 *   - los permisos heredados se desactivan (Permissions.IsActive = 0);
 *   - sus asignaciones se copian a ArchivedRolePermissions.
 *
 * Este script restaura el estado anterior para una versión previa de
 * TitanMDM: reactiva los permisos heredados y vuelve a crear sus
 * asignaciones originales (con la fecha de concesión original). Las
 * asignaciones canónicas nuevas se conservan; la versión anterior las
 * ignora. Es idempotente.
 *
 * IMPORTANTE: detener TitanMDMService antes de ejecutarlo; si arranca la
 * versión nueva, volverá a migrar las asignaciones.
 *
 *   sqlcmd -S "<servidor>\SQLEXPRESS" -E -d TitanMDM -i db\rollback_permission_catalog.sql
 */
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

INSERT INTO RolePermissions (RoleId, PermissionId, GrantedAtUtc)
SELECT a.RoleId, a.PermissionId, a.GrantedAtUtc
FROM ArchivedRolePermissions a
JOIN Roles r ON r.Id = a.RoleId
JOIN Permissions p ON p.Id = a.PermissionId
WHERE NOT EXISTS (
    SELECT 1 FROM RolePermissions rp
    WHERE rp.RoleId = a.RoleId AND rp.PermissionId = a.PermissionId);

PRINT CONCAT('Asignaciones restauradas: ', @@ROWCOUNT);

UPDATE p
SET p.IsActive = 1, p.UpdatedAtUtc = SYSUTCDATETIME()
FROM Permissions p
WHERE p.IsActive = 0
  AND EXISTS (SELECT 1 FROM ArchivedRolePermissions a WHERE a.PermissionId = p.Id
              UNION ALL
              SELECT 1 WHERE p.Code NOT LIKE '%.%.view' AND p.Code NOT LIKE '%.%.edit' AND p.Code NOT LIKE '%.%.delete');

PRINT CONCAT('Permisos heredados reactivados: ', @@ROWCOUNT);

COMMIT TRANSACTION;
