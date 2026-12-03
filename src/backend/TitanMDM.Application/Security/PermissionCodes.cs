namespace TitanMDM.Application.Security;

/*
 * Constantes tipadas de los permisos canónicos más usados.
 *
 * Los valores DEBEN existir en PermissionCatalog (lo verifica
 * PermissionCatalogTests). Convención: {modulo}.{recurso}.{accion}
 * con accion ∈ { view, edit, delete }.
 */
public static class PermissionCodes
{
    public static class Dashboard
    {
        public const string View = "dashboard.main.view";

        public const string GlobalView = "dashboard.global.view";
    }

    public static class Workspaces
    {
        public const string WindowsView = "devices.workspace.view";

        public const string AndroidView = "android.workspace.view";

        public const string AdministrationView = "settings.workspace.view";

        public const string HelpdeskView = "helpdesk.workspace.view";

        public const string PonchesView = "ponches.workspace.view";
    }

    public static class Sites
    {
        public const string View = "settings.sites.view";

        public const string Manage = "settings.sites.edit";
    }

    public static class Devices
    {
        public const string View = "devices.inventory.view";

        public const string Update = "devices.inventory.edit";

        public const string Delete = "devices.inventory.delete";

        public const string Commands = "devices.commands.edit";
    }

    public static class Enrollment
    {
        public const string View = "devices.enrollment.view";

        public const string Manage = "devices.enrollment.edit";
    }

    public static class Policies
    {
        public const string View = "policies.catalog.view";

        public const string Manage = "policies.catalog.edit";
    }

    public static class Applications
    {
        public const string View = "policies.apps.view";

        public const string Manage = "policies.apps.edit";
    }

    public static class Compliance
    {
        public const string View = "policies.compliance.view";
    }

    public static class Security
    {
        public const string View = "policies.security.view";
    }

    public static class Remote
    {
        public const string View = "remote.sessions.view";

        public const string Manage = "remote.sessions.edit";

        /// <summary>
        /// Autoriza solicitar operaciones administrativas
        /// remotas, sujeto a Site Scope, sesión conectada,
        /// lease exclusivo y ejecutor habilitado.
        ///
        /// No equivale a un token de administrador Windows.
        /// </summary>
        public const string Elevate = "remote.elevation.edit";
    }

    public static class Reports
    {
        public const string View = "reports.general.view";

        public const string Export = "reports.export.view";
    }

    public static class Users
    {
        public const string View = "settings.users.view";

        public const string Manage = "settings.users.edit";
    }

    public static class Roles
    {
        public const string View = "settings.roles.view";

        public const string Manage = "settings.roles.edit";
    }

    public static class Audit
    {
        public const string View = "settings.audit.view";
    }

    public static class Settings
    {
        public const string View = "settings.general.view";

        public const string Manage = "settings.general.edit";
    }

    public static class Helpdesk
    {
        public const string View = "helpdesk.tickets.view";

        public const string Manage = "helpdesk.administration.edit";

        public const string TicketsView = "helpdesk.tickets.view";

        public const string TicketsCreate = "helpdesk.requests.edit";

        public const string TicketsAssign = "helpdesk.assignment.edit";

        public const string TicketsComment = "helpdesk.replies.edit";

        public const string TicketsClose = "helpdesk.closure.edit";
    }

    public static class Kiosk
    {
        public const string View = "android.kiosk.view";

        public const string Manage = "android.kiosk.edit";
    }

    public static class Geofencing
    {
        public const string View = "android.geofencing.view";

        public const string Manage = "android.geofencing.edit";

        public const string Delete = "android.geofencing.delete";
    }

    public static class Ponches
    {
        public const string Manage = "ponches.administration.edit";

        public const string DashboardView = "ponches.dashboard.view";

        public const string RecordsView = "ponches.records.view";

        public const string HistoryView = "ponches.history.view";

        public const string RemoteCreate = "ponches.remote-punch.edit";

        public const string DevicesView = "ponches.devices.view";

        public const string DevicesManage = "ponches.devices.edit";

        public const string EmployeesView = "ponches.employees.view";

        public const string CollaboratorsView = "ponches.collaborators.view";

        public const string CollaboratorsManage = "ponches.collaborators.edit";

        public const string CollaboratorsSync = "ponches.biometric-sync.edit";

        public const string SchedulesView = "ponches.schedules.view";

        public const string SchedulesManage = "ponches.schedules.edit";

        public const string InventoryView = "ponches.inventory.view";

        public const string InventoryManage = "ponches.inventory.edit";

        public const string BulkExecute = "ponches.bulk.edit";

        public const string ReportsView = "ponches.reports.view";

        public const string Export = "ponches.export.view";

        public const string SyncView = "ponches.sync.view";

        public const string SyncRun = "ponches.sync.edit";

        public const string SettingsView = "ponches.settings.view";

        public const string SettingsManage = "ponches.settings.edit";

        public const string UsersView = "ponches.users.view";

        public const string AdvancedReportsView = "ponches.advanced-reports.view";

        public const string FiorellaUse = "ai.fiorella.view";
    }

    public static class AndroidEnterprise
    {
        public const string View = "android.enterprise.view";

        public const string Manage = "android.enterprise.edit";

        public const string Delete = "android.enterprise.delete";

        public const string Actions = "android.actions.edit";
    }

    public static class Inventory
    {
        public const string WorkspaceView = "inventory.workspace.view";

        public const string View = "inventory.operations.view";

        public const string Manage = "inventory.operations.edit";

        public const string DashboardView = "inventory.dashboard.view";

        public const string ReportsView = "inventory.reports.view";

        public const string ReportsExport = "inventory.export.view";

        public const string AssetsView = "inventory.assets.view";

        public const string AssetsManage = "inventory.assets.edit";

        public const string AssetsDelete = "inventory.assets.delete";

        public const string DeliveriesView = "inventory.deliveries.view";

        public const string ReturnsView = "inventory.returns.view";

        public const string ReceptionsView = "inventory.receptions.view";

        public const string EmployeesView = "inventory.employees.view";

        public const string EmployeesDelete = "inventory.employees.delete";

        public const string SessionsView = "inventory.sessions.view";

        public const string CountsView = "inventory.counts.view";

        public const string HistoryView = "inventory.history.view";

        public const string CatalogsView = "inventory.catalogs.view";

        public const string CatalogsManage = "inventory.catalogs.edit";

        public const string CatalogsDelete = "inventory.catalogs.delete";
    }
}
