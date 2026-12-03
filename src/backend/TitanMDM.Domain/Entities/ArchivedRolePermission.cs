namespace TitanMDM.Domain.Entities;

/// <summary>
/// Copia histórica de una asignación rol → permiso del modelo RBAC
/// anterior. La sincronización del catálogo mueve aquí cada asignación
/// heredada después de traducirla a sus permisos canónicos, de modo
/// que nada se pierde y la migración puede revertirse.
/// </summary>
public sealed class ArchivedRolePermission
{
    private ArchivedRolePermission()
    {
    }

    public ArchivedRolePermission(
        Guid roleId,
        Guid permissionId,
        string permissionCode,
        DateTime grantedAtUtc,
        string replacedBy)
    {
        Id = Guid.NewGuid();
        RoleId = roleId;
        PermissionId = permissionId;
        PermissionCode = permissionCode;
        GrantedAtUtc = grantedAtUtc;
        ReplacedBy = replacedBy;
        ArchivedAtUtc = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }

    public Guid RoleId { get; private set; }

    public Guid PermissionId { get; private set; }

    public string PermissionCode { get; private set; } = string.Empty;

    public DateTime GrantedAtUtc { get; private set; }

    /// <summary>Códigos canónicos concedidos en su lugar (separados por coma).</summary>
    public string ReplacedBy { get; private set; } = string.Empty;

    public DateTime ArchivedAtUtc { get; private set; }
}
