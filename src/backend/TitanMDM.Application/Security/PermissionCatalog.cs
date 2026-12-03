namespace TitanMDM.Application.Security;

/*
 * ================================================================
 * CATÁLOGO CANÓNICO DE PERMISOS (RBAC)
 * ================================================================
 *
 * Única fuente de verdad de los permisos de TitanMDM. De aquí salen:
 *
 *   - el seeder (sincronización idempotente de la tabla Permissions),
 *   - la migración de asignaciones heredadas (LegacyMap),
 *   - el árbol Módulo → Pantalla → {Ver, Editar, Borrar} que
 *     consume la pantalla Configuración → Roles y permisos.
 *
 * Convención estricta de códigos:
 *
 *     {modulo}.{pantalla_o_recurso}.{accion}
 *
 * donde {accion} ∈ { view, edit, delete }.
 *
 *   view   → consultar / acceder.
 *   edit   → crear, modificar u operar (ejecutar, asignar, sincronizar).
 *   delete → eliminar o revocar registros.
 *
 * Regla de dependencia: edit y delete implican view del MISMO
 * recurso cuando ese recurso define view. El backend la aplica al
 * guardar un rol y al migrar asignaciones heredadas; el frontend la
 * refleja visualmente.
 *
 * Agregar un permiso nuevo = agregar una línea aquí y validarlo en
 * el código. Un permiso que no se valida en ningún sitio no debe
 * existir en este catálogo.
 */
public static class PermissionCatalog
{
    public const string ViewAction = "view";

    public const string EditAction = "edit";

    public const string DeleteAction = "delete";

    public static readonly IReadOnlyList<string> Actions =
        [ViewAction, EditAction, DeleteAction];

    public sealed record ModuleDefinition(
        string Code,
        string Name,
        string Description,
        IReadOnlyList<ResourceDefinition> Resources);

    public sealed record ResourceDefinition(
        string Code,
        string Name,
        string Description,
        IReadOnlyDictionary<string, string> ActionDescriptions);

    public sealed record PermissionDefinition(
        string Code,
        string ModuleCode,
        string ModuleName,
        string ResourceCode,
        string ResourceName,
        string Action,
        string Name,
        string Description,
        int ModuleOrder,
        int ResourceOrder);

    // ============================================================
    // ÁRBOL CANÓNICO
    // ============================================================

    public static readonly IReadOnlyList<ModuleDefinition> Modules =
    [
        Module(
            "dashboard",
            "Panel principal",
            "Tableros de inicio y métricas consolidadas.",
            Resource("main", "Dashboard principal", "Dashboard de inicio de TitanMDM.",
                view: "Ver el dashboard principal."),
            Resource("global", "Dashboard general", "Métricas combinadas de todas las plataformas.",
                view: "Ver métricas combinadas de todas las plataformas.")),

        Module(
            "devices",
            "Dispositivos",
            "Flota Windows, inventario de equipos, grupos, comandos y enrolamiento.",
            Resource("workspace", "Espacio Windows", "Acceso al espacio de trabajo Windows Management.",
                view: "Acceder al espacio de trabajo Windows."),
            Resource("inventory", "Inventario de dispositivos", "Dispositivos administrados y grupos de dispositivos.",
                view: "Consultar dispositivos y grupos.",
                edit: "Modificar datos administrativos, alias y miembros de grupos.",
                delete: "Retirar dispositivos y eliminar grupos."),
            Resource("commands", "Comandos remotos", "Envío de comandos a dispositivos.",
                edit: "Enviar comandos remotos a dispositivos."),
            Resource("enrollment", "Enrolamiento", "Métodos y procesos de enrolamiento.",
                view: "Consultar métodos y procesos de enrolamiento.",
                edit: "Crear y administrar procesos de enrolamiento.")),

        Module(
            "android",
            "Android Enterprise",
            "Organización Android, kiosco, geocercas y acciones remotas.",
            Resource("workspace", "Espacio Android", "Acceso al espacio de trabajo Android Management.",
                view: "Acceder al espacio de trabajo Android."),
            Resource("enterprise", "Android Enterprise", "Organización, enrollments, Managed Play y recursos del launcher.",
                view: "Consultar estado, inventario, políticas y publicaciones.",
                edit: "Conectar la organización, crear enrollments y publicar o asignar políticas.",
                delete: "Revocar enrollments y eliminar aplicaciones o recursos del launcher."),
            Resource("actions", "Acciones remotas Android", "Bloqueo, reinicio, borrado y modo perdido.",
                edit: "Ejecutar acciones remotas sobre dispositivos Android."),
            Resource("kiosk", "Modo kiosco", "Configuraciones de modo kiosco.",
                view: "Consultar configuraciones de modo kiosco.",
                edit: "Crear y aplicar configuraciones de modo kiosco."),
            Resource("geofencing", "Geocercas", "Geocercas y reglas de ubicación.",
                view: "Consultar geocercas configuradas.",
                edit: "Crear, modificar y asignar geocercas.",
                delete: "Eliminar geocercas.")),

        Module(
            "policies",
            "Políticas y cumplimiento",
            "Políticas de administración, aplicaciones, cumplimiento y seguridad.",
            Resource("catalog", "Políticas", "Políticas de administración de dispositivos.",
                view: "Consultar políticas.",
                edit: "Crear, modificar, asignar y retirar políticas."),
            Resource("apps", "Aplicaciones", "Catálogo y distribución de aplicaciones.",
                view: "Consultar el catálogo de aplicaciones.",
                edit: "Cargar, distribuir, actualizar y retirar aplicaciones."),
            Resource("compliance", "Cumplimiento", "Estado de cumplimiento de la flota.",
                view: "Consultar el estado de cumplimiento."),
            Resource("security", "Seguridad", "Eventos y estado de seguridad.",
                view: "Consultar eventos y estado de seguridad.")),

        Module(
            "remote",
            "Soporte remoto",
            "Sesiones de soporte remoto y elevación administrativa.",
            Resource("sessions", "Sesiones remotas", "Sesiones de soporte remoto.",
                view: "Consultar sesiones de soporte remoto.",
                edit: "Iniciar y administrar sesiones remotas."),
            Resource("elevation", "Elevación administrativa", "Operaciones administrativas remotas con control exclusivo y auditoría.",
                edit: "Solicitar operaciones administrativas remotas sujetas a autorización adicional.")),

        Module(
            "inventory",
            "Inventario (ITAM)",
            "Activos, movimientos, conteos, catálogos y reportes de inventario.",
            Resource("workspace", "Espacio de Inventario", "Acceso a la tarjeta y al espacio de Inventario.",
                view: "Acceder al espacio de Inventario."),
            Resource("operations", "Operación general", "Entregas, recepciones y conteos del inventario.",
                view: "Consultar activos, entregas y conteos.",
                edit: "Registrar entregas, recepciones y conteos."),
            Resource("dashboard", "Dashboard de inventario", "KPIs y valor en libros.",
                view: "Ver KPIs, valor en libros y tendencias."),
            Resource("reports", "Reportes de inventario", "Reportes operativos y analíticos.",
                view: "Consultar reportes de inventario."),
            Resource("export", "Exportación de inventario", "Exportación a Excel y PDF.",
                view: "Exportar reportes de inventario a Excel y PDF."),
            Resource("assets", "Activos", "Activos, depreciación y códigos QR.",
                view: "Consultar activos, depreciación y códigos QR.",
                edit: "Crear y editar activos y registrar entregas y devoluciones.",
                delete: "Dar de baja y eliminar activos."),
            Resource("deliveries", "Entregas", "Entregas de equipos.",
                view: "Consultar entregas de equipos."),
            Resource("returns", "Devoluciones", "Devoluciones de equipos.",
                view: "Consultar devoluciones de equipos."),
            Resource("receptions", "Recepciones", "Recepciones de equipos.",
                view: "Consultar recepciones de equipos."),
            Resource("employees", "Colaboradores", "Colaboradores y sus asignaciones.",
                view: "Consultar colaboradores y sus asignaciones.",
                delete: "Eliminar colaboradores del inventario."),
            Resource("sessions", "Sesiones de conteo", "Sesiones de conteo físico.",
                view: "Consultar sesiones de conteo físico."),
            Resource("counts", "Conteos y conciliación", "Conteos y conciliación de sobrantes y faltantes.",
                view: "Consultar conteos y conciliación."),
            Resource("history", "Historial de activos", "Historial de cambios de los activos.",
                view: "Consultar el historial de cambios."),
            Resource("catalogs", "Catálogos", "Sucursales, departamentos, ubicaciones, fabricantes, modelos, proveedores y categorías.",
                view: "Consultar catálogos de inventario.",
                edit: "Crear y editar elementos de catálogo.",
                delete: "Eliminar elementos de catálogo.")),

        Module(
            "ponches",
            "Ponches",
            "Asistencia, relojes biométricos, colaboradores y reportes de Ponches.",
            Resource("workspace", "Espacio Ponches", "Acceso al espacio de trabajo Ponches.",
                view: "Acceder a Ponches."),
            Resource("administration", "Administración total", "Concede todas las capacidades de Ponches.",
                edit: "Administrar todo Ponches."),
            Resource("dashboard", "Dashboard", "Dashboard de asistencia.",
                view: "Ver el dashboard de Ponches."),
            Resource("records", "Ponches registrados", "Registros de asistencia.",
                view: "Consultar ponches registrados."),
            Resource("remote-punch", "Ponche remoto", "Registro manual de ponches remotos.",
                edit: "Registrar ponches remotos."),
            Resource("history", "Historial SQL", "Historial de registros en BioTime.",
                view: "Consultar el historial SQL."),
            Resource("devices", "Relojes", "Relojes biométricos.",
                view: "Consultar relojes.",
                edit: "Administrar relojes."),
            Resource("employees", "Empleados", "Empleados de BioTime.",
                view: "Consultar empleados."),
            Resource("collaborators", "Colaboradores", "Colaboradores de Ponches.",
                view: "Consultar colaboradores.",
                edit: "Editar colaboradores."),
            Resource("biometric-sync", "Sincronización biométrica", "Sincronización de colaboradores y biometría.",
                edit: "Sincronizar colaboradores y biometría."),
            Resource("schedules", "Horarios", "Horarios y turnos.",
                view: "Consultar horarios.",
                edit: "Administrar horarios."),
            Resource("inventory", "Inventario biométrico", "Inventario de huellas y rostros.",
                view: "Consultar el inventario biométrico.",
                edit: "Administrar el inventario biométrico."),
            Resource("bulk", "Operaciones masivas", "Operaciones masivas sobre relojes.",
                edit: "Ejecutar operaciones masivas."),
            Resource("reports", "Reportes de asistencia", "Reportes de asistencia.",
                view: "Consultar reportes de asistencia."),
            Resource("advanced-reports", "Reportes avanzados", "Reportes avanzados de asistencia.",
                view: "Consultar reportes avanzados."),
            Resource("export", "Exportación", "Exportación a Excel y PDF.",
                view: "Exportar a Excel y PDF."),
            Resource("sync", "Sincronización", "Sincronización con BioTime.",
                view: "Consultar el historial de sincronización.",
                edit: "Ejecutar sincronizaciones."),
            Resource("settings", "Configuración de Ponches", "Parámetros de Ponches.",
                view: "Consultar la configuración de Ponches.",
                edit: "Editar la configuración de Ponches."),
            Resource("users", "Usuarios", "Acceso a usuarios desde Ponches.",
                view: "Acceder a usuarios desde Ponches.")),

        Module(
            "helpdesk",
            "Help Desk",
            "Portal de autoservicio, consola TIC, tickets, SLA y administración de Mesa de Ayuda.",
            Resource("workspace", "Espacio Help Desk", "Acceso al espacio de trabajo de Mesa de Ayuda.",
                view: "Acceder al espacio de Mesa de Ayuda."),
            Resource("portal", "Portal de autoservicio", "Portal para colaboradores.",
                view: "Acceder al portal de autoservicio."),
            Resource("requests", "Solicitudes propias", "Tickets creados por el propio usuario.",
                view: "Consultar únicamente los tickets propios.",
                edit: "Crear, responder y reabrir solicitudes propias."),
            Resource("console", "Consola TIC", "Consola operativa de técnicos.",
                view: "Acceder a la consola de técnicos."),
            Resource("my-work", "Mi trabajo", "Bandeja de tickets asignados al técnico.",
                view: "Ver los tickets asignados al técnico actual."),
            Resource("unassigned", "Tickets sin asignar", "Bandeja de tickets pendientes de asignación.",
                view: "Ver tickets pendientes de asignación."),
            Resource("all-tickets", "Todos los tickets", "Bandeja completa dentro del alcance autorizado.",
                view: "Consultar todos los tickets dentro del alcance."),
            Resource("kanban", "Kanban", "Vista Kanban de operación.",
                view: "Usar la vista Kanban."),
            Resource("tickets", "Tickets", "Consulta y detalle operativo de tickets.",
                view: "Consultar tickets y abrir su detalle."),
            Resource("replies", "Respuestas", "Respuestas visibles para el solicitante.",
                edit: "Publicar respuestas en tickets."),
            Resource("internal-notes", "Notas internas", "Notas visibles solo para personal TIC.",
                edit: "Registrar notas internas."),
            Resource("self-assignment", "Tomar tickets", "Autoasignación de tickets.",
                edit: "Asignarse personalmente un ticket."),
            Resource("assignment", "Asignación", "Asignación de tickets a otros técnicos.",
                edit: "Asignar tickets a técnicos autorizados."),
            Resource("status", "Cambios de estado", "Transiciones del ciclo de vida del ticket.",
                edit: "Ejecutar transiciones de estado permitidas."),
            Resource("resolution", "Resolución", "Marcado de tickets como resueltos.",
                edit: "Resolver tickets."),
            Resource("closure", "Cierre", "Cierre definitivo de tickets.",
                edit: "Cerrar tickets."),
            Resource("reopen", "Reapertura", "Reapertura de tickets resueltos o cerrados.",
                edit: "Reabrir tickets."),
            Resource("sla", "SLA", "Reglas y seguimiento de acuerdos de servicio.",
                view: "Consultar vencimientos y seguimiento SLA.",
                edit: "Crear y modificar reglas SLA."),
            Resource("kpi", "KPI", "Indicadores operativos.",
                view: "Ver indicadores operativos."),
            Resource("analytics", "Gráficos", "Gráficos y tendencias operativas.",
                view: "Ver gráficos y tendencias."),
            Resource("reports", "Reportes", "Reportes de Mesa de Ayuda.",
                view: "Consultar reportes de Mesa de Ayuda."),
            Resource("export", "Exportación", "Exportación de datos y reportes.",
                view: "Exportar datos y reportes de Mesa de Ayuda."),
            Resource("sites", "Localidades", "Integración de Sites con Mesa de Ayuda.",
                view: "Usar localidades dentro de Mesa de Ayuda.",
                edit: "Administrar la cobertura de localidades."),
            Resource("groups", "Grupos de trabajo", "Grupos y cobertura operativa.",
                view: "Consultar grupos de trabajo.",
                edit: "Crear y modificar grupos de trabajo."),
            Resource("technicians", "Técnicos", "Técnicos, disponibilidad y capacidad.",
                view: "Consultar técnicos.",
                edit: "Configurar técnicos, cobertura y disponibilidad."),
            Resource("schedules", "Turnos", "Turnos y horarios operativos.",
                view: "Consultar turnos.",
                edit: "Configurar turnos y horarios."),
            Resource("categories", "Categorías", "Categorías y especialidades.",
                view: "Consultar categorías y especialidades.",
                edit: "Crear y modificar categorías y especialidades."),
            Resource("templates", "Plantillas", "Plantillas de solicitud.",
                view: "Usar plantillas disponibles.",
                edit: "Crear, editar y desactivar plantillas."),
            Resource("automation", "Automatizaciones", "Reglas automáticas de enrutamiento.",
                view: "Consultar reglas y eventos de automatización.",
                edit: "Crear y modificar reglas automáticas."),
            Resource("mail", "Correo", "Integración de correo entrante y saliente.",
                view: "Consultar el estado de la integración de correo.",
                edit: "Configurar entrada y salida de correo."),
            Resource("administration", "Administración de Help Desk", "Configuración avanzada de Mesa de Ayuda.",
                view: "Acceder a la administración de Mesa de Ayuda.",
                edit: "Administrar toda la Mesa de Ayuda.")),

        Module(
            "reports",
            "Reportes",
            "Reportes generales de la plataforma.",
            Resource("general", "Reportes generales", "Reportes de dispositivos y plataforma.",
                view: "Consultar reportes."),
            Resource("export", "Exportación", "Exportación de información y reportes.",
                view: "Exportar información y reportes.")),

        Module(
            "automation",
            "Automatización",
            "Motor de automatizaciones de TitanMDM.",
            Resource("rules", "Reglas", "Reglas, ejecuciones y tablero de automatizaciones.",
                view: "Consultar reglas, ejecuciones y tablero.",
                edit: "Crear, editar, activar, desactivar y programar reglas.",
                delete: "Eliminar reglas y sus programaciones."),
            Resource("execution", "Ejecución manual", "Ejecución manual y reintentos.",
                edit: "Ejecutar reglas manualmente y reintentar ejecuciones."),
            Resource("simulation", "Simulación", "Validación sin efectos reales.",
                edit: "Validar y simular reglas."),
            Resource("engine", "Administración del motor", "Concede todas las capacidades del motor de automatización.",
                edit: "Administrar el motor: satisface cualquier capacidad de automatización.")),

        Module(
            "settings",
            "Configuración",
            "Administración de la plataforma: usuarios, roles, localidades y auditoría.",
            Resource("workspace", "Espacio de Administración", "Acceso al espacio de administración de TitanMDM.",
                view: "Acceder al espacio de administración."),
            Resource("general", "Configuración general", "Configuración global de TitanMDM.",
                view: "Consultar la configuración.",
                edit: "Modificar la configuración global."),
            Resource("users", "Usuarios", "Usuarios administrativos.",
                view: "Consultar usuarios.",
                edit: "Crear, modificar, activar y desactivar usuarios."),
            Resource("roles", "Roles y permisos", "Roles y matriz de permisos.",
                view: "Consultar roles y permisos.",
                edit: "Crear roles y asignar permisos."),
            Resource("sites", "Localidades", "Localidades y ubicaciones.",
                view: "Consultar localidades.",
                edit: "Crear, modificar y administrar localidades."),
            Resource("audit", "Auditoría", "Registro de auditoría.",
                view: "Consultar el registro de auditoría.")),

        Module(
            "ai",
            "Agentes IA",
            "Asistentes de inteligencia artificial.",
            Resource("fiorella", "Fiorella", "Asistente de IA de Ponches.",
                view: "Usar Fiorella."))
    ];

    // ============================================================
    // CATÁLOGO PLANO
    // ============================================================

    public static readonly IReadOnlyList<PermissionDefinition> All =
        BuildFlatCatalog();

    private static readonly Dictionary<string, PermissionDefinition> ByCode =
        All.ToDictionary(
            x => x.Code,
            StringComparer.OrdinalIgnoreCase);

    public static bool IsDefined(string code) =>
        ByCode.ContainsKey(code);

    /// <summary>
    /// Rol de acceso total: "SuperAdmin" con cualquier variante de
    /// mayúsculas, espacios, guiones o guiones bajos ("Super Admin",
    /// "super_admin"...). Quien lo tenga recibe el 100 % del catálogo.
    /// </summary>
    public static bool IsSuperAdminRole(string? roleName) =>
        roleName is not null
        &&
        string.Equals(
            new string(roleName.Where(char.IsLetterOrDigit).ToArray()),
            "superadmin",
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Permisos efectivos de un usuario: los asignados (traducidos si
    /// fueran heredados) o el catálogo completo si tiene un rol
    /// SuperAdmin.
    /// </summary>
    public static string[] EffectivePermissions(
        IEnumerable<string> roles,
        IEnumerable<string> assigned)
    {
        if (roles.Any(IsSuperAdminRole))
        {
            return All.Select(x => x.Code).ToArray();
        }

        return TranslateLegacy(assigned)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public static PermissionDefinition? Find(string code) =>
        ByCode.GetValueOrDefault(code);

    /// <summary>
    /// Código "view" del mismo recurso que implica un permiso
    /// edit/delete, o null si no aplica.
    /// </summary>
    public static string? ImpliedView(string code)
    {
        var definition = Find(code);

        if (definition is null || definition.Action == ViewAction)
        {
            return null;
        }

        var view = $"{definition.ModuleCode}.{definition.ResourceCode}.{ViewAction}";

        return ByCode.ContainsKey(view) ? view : null;
    }

    /// <summary>
    /// Agrega a <paramref name="codes"/> las dependencias view
    /// implícitas y descarta códigos fuera del catálogo.
    /// </summary>
    public static HashSet<string> Normalize(IEnumerable<string> codes)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var code in codes)
        {
            if (!IsDefined(code))
            {
                continue;
            }

            result.Add(code);

            if (ImpliedView(code) is { } view)
            {
                result.Add(view);
            }
        }

        return result;
    }

    /// <summary>
    /// Traduce códigos heredados a canónicos (con dependencias) y
    /// conserva los ya canónicos. Usado por la migración de datos y
    /// por la compatibilidad de tokens emitidos antes de la migración.
    /// </summary>
    public static HashSet<string> TranslateLegacy(IEnumerable<string> codes)
    {
        var expanded = new List<string>();

        foreach (var code in codes)
        {
            if (LegacyMap.TryGetValue(code, out var targets))
            {
                expanded.AddRange(targets);
            }
            else
            {
                expanded.Add(code);
            }
        }

        return Normalize(expanded);
    }

    // ============================================================
    // MAPA HEREDADO → CANÓNICO
    // ============================================================

    /*
     * Cada código del modelo anterior se traduce a uno o más códigos
     * canónicos. Las fusiones solo agrupan duplicados reales (el
     * backend ya los evaluaba como equivalentes con OR). Las
     * divisiones edit/delete conceden ambos para no retirar acceso
     * existente.
     *
     * Los códigos con lista vacía eran permisos fantasma (no se
     * validaban en ningún punto) y se eliminan sin reemplazo.
     */
    public static readonly IReadOnlyDictionary<string, string[]> LegacyMap =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // Dashboard
            ["dashboard.view"] = ["dashboard.main.view"],

            // Workspaces
            ["workspace.windows.view"] = ["devices.workspace.view"],
            ["workspace.android.view"] = ["android.workspace.view"],
            ["workspace.administration.view"] = ["settings.workspace.view"],
            ["workspace.helpdesk.view"] = ["helpdesk.workspace.view"],
            ["workspace.ponches.view"] = ["ponches.workspace.view"],
            ["workspace.inventory.view"] = ["inventory.workspace.view"],

            // Dispositivos
            ["devices.view"] = ["devices.inventory.view"],
            ["devices.update"] = ["devices.inventory.edit"],
            ["devices.delete"] = ["devices.inventory.delete"],
            ["devices.create"] = [],
            ["devices.commands"] = ["devices.commands.edit"],
            ["enrollment.view"] = ["devices.enrollment.view"],
            ["enrollment.manage"] = ["devices.enrollment.edit"],

            // Android
            ["android.enterprise.manage"] = ["android.enterprise.edit", "android.enterprise.delete"],
            ["android.enterprise.actions"] = ["android.actions.edit"],
            ["kiosk.view"] = ["android.kiosk.view"],
            ["kiosk.manage"] = ["android.kiosk.edit"],
            ["geofencing.view"] = ["android.geofencing.view"],
            ["geofencing.manage"] = ["android.geofencing.edit", "android.geofencing.delete"],

            // Políticas y cumplimiento
            ["policies.view"] = ["policies.catalog.view"],
            ["policies.manage"] = ["policies.catalog.edit"],
            ["apps.view"] = ["policies.apps.view"],
            ["apps.manage"] = ["policies.apps.edit"],
            ["compliance.view"] = ["policies.compliance.view"],
            ["compliance.manage"] = [],
            ["security.view"] = ["policies.security.view"],
            ["security.manage"] = [],

            // Soporte remoto
            ["remote.view"] = ["remote.sessions.view"],
            ["remote.manage"] = ["remote.sessions.edit"],
            ["remote.elevate"] = ["remote.elevation.edit"],

            // Reportes
            ["reports.view"] = ["reports.general.view"],
            ["reports.export"] = ["reports.export.view"],

            // Configuración
            ["settings.view"] = ["settings.general.view"],
            ["settings.manage"] = ["settings.general.edit"],
            ["users.view"] = ["settings.users.view"],
            ["users.manage"] = ["settings.users.edit"],
            ["roles.view"] = ["settings.roles.view"],
            ["roles.manage"] = ["settings.roles.edit"],
            ["sites.view"] = ["settings.sites.view"],
            ["sites.manage"] = ["settings.sites.edit"],
            ["audit.view"] = ["settings.audit.view"],

            // Help Desk
            ["helpdesk.portal.access"] = ["helpdesk.portal.view"],
            ["helpdesk.agent.access"] = ["helpdesk.console.view"],
            ["helpdesk.admin.access"] = ["helpdesk.administration.view"],
            ["helpdesk.manage"] = ["helpdesk.administration.edit"],
            ["helpdesk.request.own.view"] = ["helpdesk.requests.view"],
            ["helpdesk.request.create"] = ["helpdesk.requests.edit"],
            ["helpdesk.request.own.comment"] = ["helpdesk.requests.edit"],
            ["helpdesk.request.own.reopen"] = ["helpdesk.requests.edit"],
            ["helpdesk.request.own.confirm"] = [],
            ["tickets.create"] = ["helpdesk.requests.edit"],
            ["helpdesk.inbox.my-work"] = ["helpdesk.my-work.view"],
            ["helpdesk.inbox.unassigned"] = ["helpdesk.unassigned.view"],
            ["helpdesk.inbox.all"] = ["helpdesk.all-tickets.view"],
            ["helpdesk.inbox.escalated"] = [],
            ["helpdesk.view"] = ["helpdesk.tickets.view"],
            ["tickets.view"] = ["helpdesk.tickets.view"],
            ["helpdesk.ticket.details.view"] = ["helpdesk.tickets.view"],
            ["helpdesk.ticket.comment"] = ["helpdesk.replies.edit"],
            ["tickets.comment"] = ["helpdesk.replies.edit"],
            ["helpdesk.ticket.internal-note"] = ["helpdesk.internal-notes.edit"],
            ["helpdesk.ticket.take"] = ["helpdesk.self-assignment.edit"],
            ["helpdesk.ticket.assign"] = ["helpdesk.assignment.edit"],
            ["tickets.assign"] = ["helpdesk.assignment.edit"],
            ["helpdesk.ticket.transfer"] = [],
            ["helpdesk.ticket.transition"] = ["helpdesk.status.edit"],
            ["helpdesk.ticket.resolve"] = ["helpdesk.resolution.edit"],
            ["helpdesk.ticket.close"] = ["helpdesk.closure.edit"],
            ["tickets.close"] = ["helpdesk.closure.edit"],
            ["helpdesk.ticket.reopen"] = ["helpdesk.reopen.edit"],
            ["helpdesk.sla.manage"] = ["helpdesk.sla.edit"],
            ["helpdesk.reports.export"] = ["helpdesk.export.view"],
            ["helpdesk.sites.manage"] = ["helpdesk.sites.edit"],
            ["helpdesk.groups.manage"] = ["helpdesk.groups.edit"],
            ["helpdesk.technicians.manage"] = ["helpdesk.technicians.edit"],
            ["helpdesk.schedules.manage"] = ["helpdesk.schedules.edit"],
            ["helpdesk.categories.manage"] = ["helpdesk.categories.edit"],
            ["helpdesk.templates.manage"] = ["helpdesk.templates.edit"],
            ["helpdesk.automation.manage"] = ["helpdesk.automation.edit"],
            ["helpdesk.mail.manage"] = ["helpdesk.mail.edit"],
            ["helpdesk.workflows.view"] = [],
            ["helpdesk.workflows.manage"] = [],
            ["helpdesk.ai.use"] = [],
            ["helpdesk.ai.view"] = [],
            ["helpdesk.ai.manage"] = [],

            // Ponches
            ["ponches.manage"] = ["ponches.administration.edit"],
            ["ponches.remote.create"] = ["ponches.remote-punch.edit"],
            ["ponches.devices.manage"] = ["ponches.devices.edit"],
            ["ponches.collaborators.manage"] = ["ponches.collaborators.edit"],
            ["ponches.collaborators.sync"] = ["ponches.biometric-sync.edit"],
            ["ponches.schedules.manage"] = ["ponches.schedules.edit"],
            ["ponches.inventory.manage"] = ["ponches.inventory.edit"],
            ["ponches.bulk.execute"] = ["ponches.bulk.edit"],
            ["ponches.export"] = ["ponches.export.view"],
            ["ponches.sync.run"] = ["ponches.sync.edit"],
            ["ponches.settings.manage"] = ["ponches.settings.edit"],
            ["ponches.fiorella.use"] = ["ai.fiorella.view"],

            // Inventario
            ["inventory.view"] = ["inventory.operations.view"],
            ["inventory.manage"] =
            [
                "inventory.operations.edit",
                "inventory.assets.delete",
                "inventory.employees.delete",
                "inventory.catalogs.delete"
            ],
            ["inventory.reports.export"] = ["inventory.export.view"],
            ["inventory.assets.manage"] =
            [
                "inventory.assets.edit",
                "inventory.assets.delete",
                "inventory.employees.delete"
            ],
            ["inventory.catalogs.manage"] = ["inventory.catalogs.edit", "inventory.catalogs.delete"],

            // Automatización
            ["automation.view"] = ["automation.rules.view"],
            ["automation.create"] = ["automation.rules.edit"],
            ["automation.edit"] = ["automation.rules.edit"],
            ["automation.manage"] = ["automation.rules.edit", "automation.rules.delete"],
            ["automation.execute"] = ["automation.execution.edit"],
            ["automation.simulate"] = ["automation.simulation.edit"],
            ["automation.admin"] = ["automation.engine.edit", "automation.rules.delete"]
        };

    // ============================================================
    // BUILDERS
    // ============================================================

    private static ModuleDefinition Module(
        string code,
        string name,
        string description,
        params ResourceDefinition[] resources) =>
        new(code, name, description, resources);

    private static ResourceDefinition Resource(
        string code,
        string name,
        string description,
        string? view = null,
        string? edit = null,
        string? delete = null)
    {
        var actions = new Dictionary<string, string>(StringComparer.Ordinal);

        if (view is not null)
        {
            actions[ViewAction] = view;
        }

        if (edit is not null)
        {
            actions[EditAction] = edit;
        }

        if (delete is not null)
        {
            actions[DeleteAction] = delete;
        }

        return new ResourceDefinition(code, name, description, actions);
    }

    private static string ActionLabel(string action) =>
        action switch
        {
            ViewAction => "Ver",
            EditAction => "Editar",
            DeleteAction => "Borrar",
            _ => action
        };

    private static List<PermissionDefinition> BuildFlatCatalog()
    {
        var result = new List<PermissionDefinition>();

        for (var moduleIndex = 0; moduleIndex < Modules.Count; moduleIndex++)
        {
            var module = Modules[moduleIndex];

            for (var resourceIndex = 0; resourceIndex < module.Resources.Count; resourceIndex++)
            {
                var resource = module.Resources[resourceIndex];

                foreach (var action in Actions)
                {
                    if (!resource.ActionDescriptions.TryGetValue(action, out var description))
                    {
                        continue;
                    }

                    result.Add(
                        new PermissionDefinition(
                            $"{module.Code}.{resource.Code}.{action}",
                            module.Code,
                            module.Name,
                            resource.Code,
                            resource.Name,
                            action,
                            $"{resource.Name}: {ActionLabel(action)}",
                            description,
                            moduleIndex,
                            resourceIndex));
                }
            }
        }

        return result;
    }
}
