namespace TitanMDM.Infrastructure.Assistant.Tools;

/// <summary>
/// Módulos de la consola en los que aplica cada herramienta (claves
/// de <see cref="TitanMDM.Application.Assistant.AssistantModuleCatalog"/>).
/// Titan muestra y prioriza en cada pantalla solo lo que corresponde.
/// </summary>
internal static class AssistantToolModules
{
    public static readonly string[] Helpdesk =
    {
        "helpdesk",
        "dashboard",
    };

    public static readonly string[] MySupport =
    {
        "helpdesk",
        "my-support",
        "dashboard",
    };

    public static readonly string[] Devices =
    {
        "dashboard",
        "devices",
        "device-detail",
        "groups",
        "enrollment",
        "security",
        "compliance",
        "kiosk",
        "android-launcher",
        "android-control",
        "geofencing",
        "fleet-map",
        "remote",
        "apps",
    };

    public static readonly string[] DeviceActions =
    {
        "dashboard",
        "devices",
        "device-detail",
        "groups",
        "security",
        "compliance",
        "kiosk",
        "android-control",
        "geofencing",
        "fleet-map",
    };

    public static readonly string[] Policies =
    {
        "policies",
        "policy-editor",
        "compliance",
        "kiosk",
        "groups",
        "android-launcher",
    };

    public static readonly string[] DevicePolicies =
    {
        "devices",
        "device-detail",
        "policies",
        "policy-editor",
        "compliance",
    };

    public static readonly string[] Applications =
    {
        "apps",
        "devices",
        "device-detail",
        "android-launcher",
        "kiosk",
    };

    public static readonly string[] Reports =
    {
        "reports",
        "dashboard",
        "audit",
    };

    public static readonly string[] Automation =
    {
        "automation",
    };
}
