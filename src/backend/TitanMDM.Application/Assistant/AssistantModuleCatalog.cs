namespace TitanMDM.Application.Assistant;

/// <summary>
/// Catálogo de la consola tal como la conoce Titan. La consola tiene
/// módulos (espacios de trabajo: Inicio, Windows, Android, Mesa de
/// ayuda, Inventario, Configuraciones y Ponches) y pantallas que se
/// comparten entre módulos (Dashboard, Dispositivos, Reportes...). Titan
/// nombra siempre "Módulo › Pantalla" para no confundir, por ejemplo,
/// el Dashboard de Windows con el de Android.
///
/// Ponches queda excluido: ahí atiende Fiorella, no Titan.
/// </summary>
public static class AssistantModuleCatalog
{
    public const string General = "general";

    public const string Ponches = "ponches";

    private sealed record Entry(
        string Title,
        string Purpose,
        string[] Guide,
        string[] Suggestions,
        bool Available = true);

    /// <summary>
    /// Módulos de la consola (espacios de trabajo), en el orden del menú.
    /// </summary>
    private static readonly Dictionary<string, string> Workspaces =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["windows"] = "Windows",
            ["android"] = "Android",
            ["helpdesk"] = "Mesa de ayuda",
            ["inventory"] = "Inventario",
            ["administration"] = "Configuraciones",
            [Ponches] = "Ponches",
        };

    /// <summary>
    /// Secciones del módulo Inventario (activos fijos: CK65, RP4D...).
    /// </summary>
    private static readonly Dictionary<string, string> InventorySections =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["dashboard"] = "Panel ejecutivo",
            ["assets"] = "Activos tecnológicos",
            ["employees"] = "Empleados",
            ["reports"] = "Reportes",
            ["deliveries"] = "Entregas",
            ["returns"] = "Devoluciones",
            ["receptions"] = "Recepciones",
            ["maintenance"] = "Mantenimientos",
            ["physical"] = "Inventario físico",
            ["departments"] = "Departamentos",
            ["branches"] = "Sucursales",
            ["locations"] = "Ubicaciones",
            ["manufacturers"] = "Fabricantes",
            ["models"] = "Modelos",
            ["categories"] = "Categorías",
            ["suppliers"] = "Proveedores",
        };

    private static readonly Dictionary<string, Entry> Modules =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["home"] = new(
                "Inicio",
                "Pantalla de inicio de Titan Workspace: desde aquí se elige el módulo (Windows, Android, Mesa de ayuda, Inventario, Configuraciones o Ponches).",
                new[]
                {
                    "Entrar a un módulo de la lista.",
                    "Ver sus solicitudes de soporte en Mis solicitudes.",
                },
                new[]
                {
                    "¿Qué hace cada módulo?",
                    "¿En qué módulo inscribo una CK65?",
                }),

            ["dashboard"] = new(
                "Dashboard",
                "Resumen del módulo: dispositivos, cumplimiento, alertas y actividad reciente.",
                new[]
                {
                    "Ver indicadores generales y saltar al módulo que necesite atención.",
                },
                new[]
                {
                    "¿Cuántos dispositivos no cumplen?",
                    "Dame un resumen de la flota.",
                }),

            ["devices"] = new(
                "Dispositivos",
                "Listado de equipos administrados (Windows y Android) con estado, cumplimiento y última conexión.",
                new[]
                {
                    "Buscar y filtrar equipos por plataforma, estado o cumplimiento.",
                    "Abrir el detalle de un equipo para ver inventario, políticas y comandos.",
                },
                new[]
                {
                    "¿Qué equipos están desconectados?",
                    "Busca las CK65 que no cumplen.",
                }),

            ["device-detail"] = new(
                "Detalle de dispositivo",
                "Ficha de un equipo: estado, inventario de hardware y apps, políticas aplicadas, ubicación y comandos.",
                new[]
                {
                    "Revisar estado, apps instaladas y políticas del equipo.",
                    "Enviar comandos (ping, ubicación, inventario, alarma) si el rol lo permite.",
                },
                new[]
                {
                    "¿Qué políticas tiene este equipo?",
                    "Pídele la ubicación a este equipo.",
                }),

            ["groups"] = new(
                "Grupos",
                "Agrupación de dispositivos para asignar políticas y comandos en bloque.",
                new[] { "Crear grupos y asignarles equipos y políticas." },
                new[] { "¿Qué equipos hay en cada grupo?" }),

            ["enrollment"] = new(
                "Inscripción",
                "Alta de equipos: tokens y códigos QR de inscripción Android y Windows.",
                new[]
                {
                    "Generar tokens o QR de inscripción.",
                    "Revisar qué equipos se inscribieron recientemente.",
                },
                new[] { "¿Cómo inscribo una CK65 sin cámara?" }),

            ["policies"] = new(
                "Políticas",
                "Políticas de configuración y seguridad que se aplican a los equipos.",
                new[] { "Crear, editar y asignar políticas a equipos o grupos." },
                new[] { "Lista las políticas activas.", "¿Qué hace la política de kiosco?" }),

            ["policy-editor"] = new(
                "Editor de políticas",
                "Edición de una política: restricciones, apps obligatorias, launcher y seguridad.",
                new[] { "Ajustar reglas y apps obligatorias de la política y guardarla." },
                new[] { "¿Qué equipos reciben esta política?" }),

            ["apps"] = new(
                "Aplicaciones",
                "Inventario de apps instaladas, catálogo de APK/instaladores propios y despliegues.",
                new[]
                {
                    "Subir versiones de una app (APK) al catálogo.",
                    "Crear despliegues para instalar apps en equipos o grupos.",
                    "Ver en qué equipos está instalada una app.",
                },
                new[]
                {
                    "¿En cuántos equipos está instalada esta app?",
                    "¿Por qué una app no se instala en una CK65?",
                }),

            ["security"] = new(
                "Seguridad",
                "Hallazgos de seguridad de los equipos (root, ADB, cifrado, antivirus).",
                new[] { "Revisar riesgos por equipo y priorizar la remediación." },
                new[] { "¿Qué equipos tienen ADB habilitado?" }),

            ["compliance"] = new(
                "Cumplimiento",
                "Estado de cumplimiento de los equipos frente a sus políticas.",
                new[] { "Ver qué equipos no cumplen y por qué." },
                new[] { "¿Cuáles equipos no cumplen y por qué?" }),

            ["kiosk"] = new(
                "Kiosco y equipos dedicados",
                "Configuración de modo kiosco/dedicado para equipos de uso específico.",
                new[] { "Definir apps permitidas y comportamiento del modo kiosco." },
                new[] { "¿Qué equipos están en modo kiosco?" }),

            ["android-launcher"] = new(
                "Titan Launcher",
                "Launcher administrado de Android: apps visibles, apariencia y apps obligatorias.",
                new[] { "Configurar el launcher y las apps obligatorias que se instalan en Android." },
                new[] { "¿Qué apps obligatorias tiene el launcher?" }),

            ["android-control"] = new(
                "Centro de control Android",
                "Operación diaria de la flota Android: estado, comandos y seguimiento.",
                new[] { "Enviar comandos a equipos Android y revisar su resultado." },
                new[] { "¿Qué equipos Android no reportan hace más de un día?" }),

            ["geofencing"] = new(
                "Geocercas",
                "Zonas geográficas y alertas de entrada/salida de equipos.",
                new[] { "Definir geocercas y revisar eventos de entrada y salida." },
                new[] { "¿Qué equipos salieron de su zona hoy?" }),

            ["fleet-map"] = new(
                "Mapa de flota",
                "Ubicación de los equipos en el mapa según su último reporte.",
                new[]
                {
                    "Ver dónde está cada equipo y cuándo reportó por última vez.",
                    "Pedir una ubicación nueva a un equipo si el rol lo permite.",
                },
                new[] { "¿Dónde está la CK65 de almacén?", "Pide la ubicación a un equipo." }),

            ["automation"] = new(
                "Automatización",
                "Reglas CUANDO / SI / ENTONCES que ejecutan acciones automáticas.",
                new[] { "Crear y revisar reglas automáticas y su historial." },
                new[] { "¿Qué automatizaciones están activas?" }),

            ["remote"] = new(
                "Soporte remoto",
                "Directorio de equipos Windows para sesiones de soporte remoto.",
                new[] { "Iniciar una sesión remota con un equipo autorizado." },
                new[] { "¿Qué equipos Windows están en línea?" }),

            ["reports"] = new(
                "Reportes",
                "Reportes de dispositivos, comandos, cumplimiento y aplicaciones con exportación a Excel.",
                new[] { "Filtrar reportes y exportarlos a Excel." },
                new[] { "Dame el resumen de reportes de esta semana." }),

            ["audit"] = new(
                "Auditoría",
                "Registro de acciones administrativas realizadas en la plataforma.",
                new[] { "Buscar quién hizo qué y cuándo." },
                new[] { "¿Qué puedo revisar en auditoría?" }),

            ["users"] = new(
                "Usuarios",
                "Administración de cuentas de usuario de la consola.",
                new[] { "Crear usuarios, asignar roles y localidades." },
                new[] { "¿Cómo le doy acceso a un técnico nuevo?" }),

            ["roles"] = new(
                "Roles",
                "Roles y permisos (RBAC) de la consola.",
                new[] { "Definir qué puede hacer cada rol." },
                new[] { "¿Qué permiso necesito para enviar comandos?" }),

            ["sites"] = new(
                "Localidades",
                "Sitios o sucursales que delimitan el alcance de usuarios y equipos.",
                new[] { "Crear localidades y asignarles equipos y usuarios." },
                new[] { "¿Cómo limito a un usuario a una localidad?" }),

            ["settings"] = new(
                "Configuración",
                "Ajustes generales de la plataforma.",
                new[] { "Configurar integraciones y parámetros generales." },
                new[] { "¿Qué puedo configurar aquí?" }),

            ["ai-settings"] = new(
                "Proveedores de IA",
                "Configuración de los proveedores de IA de Titan.",
                new[] { "Elegir y probar el proveedor de IA." },
                new[] { "¿Qué proveedor de IA está activo?" }),

            ["helpdesk"] = new(
                "Mesa de ayuda",
                "Gestión de tickets: bandeja, asignación, SLA, seguimiento y reportes de soporte.",
                new[]
                {
                    "Revisar tickets asignados y su SLA.",
                    "Responder, asignar o cerrar tickets desde la pantalla del ticket.",
                },
                new[]
                {
                    "¿Qué tickets tengo asignados?",
                    "¿Qué tickets están por vencer su SLA?",
                }),

            ["my-support"] = new(
                "Mis solicitudes",
                "Solicitudes de soporte creadas por el propio usuario.",
                new[] { "Crear una solicitud y seguir su estado." },
                new[] { "¿Cómo va mi solicitud?" }),

            ["inventory"] = new(
                "Inventario",
                "Inventario de activos fijos de la empresa (por ejemplo, las CK65 y RP4D que se entregan a los empleados): activos, entregas, devoluciones, recepciones, mantenimientos y conteos físicos. No es el listado de dispositivos administrados por MDM (ese está en Windows o Android › Dispositivos).",
                new[]
                {
                    "Registrar y consultar activos tecnológicos y a quién están asignados.",
                    "Registrar entregas, devoluciones, recepciones y mantenimientos.",
                    "Hacer conteos de inventario físico y consultar reportes.",
                },
                new[]
                {
                    "¿Cuántas entregas se hicieron hoy?",
                    "¿Cuántas devoluciones pendientes hay?",
                    "Exporta las entregas pendientes a Excel",
                }),

            [Ponches] = new(
                "Ponches",
                "Control de asistencia. En este módulo atiende Fiorella, no Titan.",
                Array.Empty<string>(),
                Array.Empty<string>(),
                Available: false),

            [General] = new(
                "Consola TitanMDM",
                "Consola de administración de dispositivos de la empresa.",
                new[] { "Navegar a cualquier módulo desde el menú lateral." },
                new[] { "¿Qué puedes hacer por mí?" }),
        };

    /// <summary>
    /// Normaliza la clave de módulo recibida del navegador. Un
    /// valor desconocido se trata como <see cref="General"/>.
    /// </summary>
    public static string Normalize(string? module)
    {
        var key = module?.Trim();

        return key is not null && Modules.ContainsKey(key)
            ? key.ToLowerInvariant()
            : General;
    }

    public static bool IsExcluded(string? module, string? workspace = null)
    {
        return string.Equals(
                   Normalize(module),
                   Ponches,
                   StringComparison.Ordinal) ||
               string.Equals(
                   workspace?.Trim(),
                   Ponches,
                   StringComparison.OrdinalIgnoreCase);
    }

    public static AssistantModuleInfo Describe(
        string? module,
        string? workspace = null,
        string? route = null)
    {
        var key = IsExcluded(module, workspace) ? Ponches : Normalize(module);
        var entry = Modules[key];
        var workspaceKey = NormalizeWorkspace(workspace);

        return new AssistantModuleInfo(
            key,
            DisplayTitle(key, entry.Title, workspaceKey, route),
            entry.Purpose,
            entry.Available,
            entry.Guide,
            entry.Suggestions,
            workspaceKey,
            workspaceKey is null ? "Inicio" : Workspaces[workspaceKey]);
    }

    public static string? NormalizeWorkspace(string? workspace)
    {
        var key = workspace?.Trim();

        return key is not null && Workspaces.ContainsKey(key)
            ? key.ToLowerInvariant()
            : null;
    }

    /// <summary>
    /// "Módulo › Pantalla": el Dashboard de Windows y el de Android son
    /// pantallas distintas para el usuario aunque compartan código.
    /// </summary>
    private static string DisplayTitle(
        string key,
        string screenTitle,
        string? workspaceKey,
        string? route)
    {
        if (key == "inventory")
        {
            var section = InventorySection(route);

            return section is null
                ? "Inventario"
                : $"Inventario › {section}";
        }

        if (key is "home" or General or Ponches || workspaceKey is null)
        {
            return screenTitle;
        }

        var workspaceTitle = Workspaces[workspaceKey];

        return string.Equals(workspaceTitle, screenTitle, StringComparison.OrdinalIgnoreCase)
            ? screenTitle
            : $"{workspaceTitle} › {screenTitle}";
    }

    private static string? InventorySection(string? route)
    {
        // La consola envía /inventory/<sección> (p. ej. /inventory/assets).
        var parts = route?.Split('/', StringSplitOptions.RemoveEmptyEntries);

        return parts is { Length: >= 2 } &&
               string.Equals(parts[0], "inventory", StringComparison.OrdinalIgnoreCase) &&
               InventorySections.TryGetValue(parts[1], out var title)
            ? title
            : null;
    }

    public static IReadOnlyCollection<string> Keys => Modules.Keys;

    public const string ExcludedMessage =
        "Titan no atiende en Ponches. En ese módulo te ayuda Fiorella.";
}
