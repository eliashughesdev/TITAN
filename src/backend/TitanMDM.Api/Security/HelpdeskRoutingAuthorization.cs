using System.Security.Claims;

namespace TitanMDM.Api.Security;

/*
 * ============================================================
 * TITANMDM HELPDESK — AUTORIZACIÓN DE ROUTING (FUENTE ÚNICA)
 * ============================================================
 *
 * Los controladores de routing (operaciones, cola y
 * diagnósticos) compartían comprobaciones manuales con
 * conjuntos de permisos ligeramente distintos, lo que hacía
 * que un mismo usuario pudiera ver una pantalla y no otra.
 *
 * Esta clase centraliza los conjuntos de permisos aceptados.
 * Los conjuntos son la UNIÓN de los permisos que ya aceptaba
 * cada controlador, por lo que ningún permiso existente se
 * elimina ni se debilita accidentalmente.
 *
 * Cualquier ajuste de permisos de routing debe hacerse aquí.
 */

public static class HelpdeskRoutingAuthorization
{
    /// <summary>
    /// Permisos que autorizan la lectura de información de
    /// routing (cola, salud del motor y diagnósticos).
    /// </summary>
    public static readonly string[]
        ViewPermissions =
        [
            "helpdesk.automation.view",
            "helpdesk.automation.edit",
            "helpdesk.technicians.view",
            "helpdesk.technicians.edit",
            "helpdesk.groups.view",
            "helpdesk.groups.edit",
            "helpdesk.administration.view",

            // Compatibilidad operativa / legacy
            "helpdesk.tickets.view",
            "helpdesk.tickets.view",
            "helpdesk.tickets.view",
            "helpdesk.administration.edit",
            "settings.general.edit"
        ];

    /// <summary>
    /// Permisos que autorizan mutaciones de routing
    /// (reprocesar, asignar y reasignar).
    /// </summary>
    public static readonly string[]
        ManagePermissions =
        [
            "helpdesk.automation.edit",
            "helpdesk.technicians.edit",
            "helpdesk.groups.edit",
            "helpdesk.administration.view",

            // Compatibilidad operativa / legacy
            "helpdesk.assignment.edit",
            "helpdesk.assignment.edit",
            "helpdesk.administration.edit",
            "settings.general.edit"
        ];

    public static bool CanView(
        ClaimsPrincipal user)
    {
        return HasAnyPermission(
            user,
            ViewPermissions);
    }

    public static bool CanManage(
        ClaimsPrincipal user)
    {
        return HasAnyPermission(
            user,
            ManagePermissions);
    }

    public static bool HasAnyPermission(
        ClaimsPrincipal user,
        params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(permissions);

        return user.Claims.Any(
            claim =>
                claim.Type ==
                    "permission"
                &&
                permissions.Any(
                    permission =>
                        string.Equals(
                            claim.Value,
                            permission,
                            StringComparison.OrdinalIgnoreCase)));
    }
}
