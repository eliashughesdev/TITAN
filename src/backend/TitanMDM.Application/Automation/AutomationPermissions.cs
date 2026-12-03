namespace TitanMDM.Application.Automation;

/*
 * Códigos de permiso del motor de automatización.
 *
 * Los permisos se definen y siembran desde PermissionCatalog
 * (módulo "automation"). Aquí solo viven las constantes y la regla
 * de concesión del motor.
 *
 * Create, Edit y Manage eran tres códigos distintos que el motor
 * evaluaba como equivalentes; hoy los tres apuntan al mismo permiso
 * canónico "automation.rules.edit" y se conservan como alias para
 * no reescribir cada punto de validación.
 */
public static class AutomationPermissions
{
    public const string View = "automation.rules.view";

    public const string RulesEdit = "automation.rules.edit";

    public const string Create = RulesEdit;

    public const string Edit = RulesEdit;

    public const string Manage = RulesEdit;

    public const string RulesDelete = "automation.rules.delete";

    public const string Execute = "automation.execution.edit";

    public const string Simulate = "automation.simulation.edit";

    /// <summary>
    /// Administración del motor: satisface cualquier capacidad,
    /// incluidas las operaciones destructivas.
    /// </summary>
    public const string Admin = "automation.engine.edit";

    public static readonly IReadOnlyCollection<string>
        CreateEquivalents = [RulesEdit, Admin];

    public static readonly IReadOnlyCollection<string>
        EditEquivalents = [RulesEdit, Admin];

    public static readonly IReadOnlyCollection<string>
        AdminEquivalents = [Admin];

    /*
     * Devuelve el conjunto de códigos que conceden la capacidad
     * solicitada. "automation.engine.edit" satisface cualquier
     * capacidad del motor y "automation.rules.edit" incluye la
     * consulta de reglas.
     *
     * Sólo se expanden códigos propios del motor; permisos externos
     * (p. ej. "devices.commands.edit") se devuelven tal cual para no
     * ampliar privilegios fuera del motor.
     */
    public static IReadOnlyCollection<string> GrantingCodes(
        string permissionCode)
    {
        if (string.Equals(permissionCode, View, StringComparison.OrdinalIgnoreCase))
        {
            return [View, RulesEdit, Admin];
        }

        if (string.Equals(permissionCode, RulesEdit, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(permissionCode, RulesDelete, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(permissionCode, Execute, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(permissionCode, Simulate, StringComparison.OrdinalIgnoreCase))
        {
            return [permissionCode, Admin];
        }

        if (string.Equals(permissionCode, Admin, StringComparison.OrdinalIgnoreCase))
        {
            return [Admin];
        }

        return [permissionCode];
    }
}
