/*
 * Catálogo de permisos del frontend TitanMDM.
 * Los valores deben coincidir con PermissionCatalog en el backend
 * (convencion {modulo}.{recurso}.{accion}, accion = view | edit | delete).
 */

export const Permissions = {
  dashboard: {
    view: 'dashboard.main.view',
    globalView: 'dashboard.global.view',
  },

  workspace: {
    windows: {
      view: 'devices.workspace.view',
    },
    android: {
      view: 'android.workspace.view',
    },
    administration: {
      view: 'settings.workspace.view',
    },
    helpdesk: {
      view: 'helpdesk.workspace.view',
    },
  },

  devices: {
    view: 'devices.inventory.view',
    update: 'devices.inventory.edit',
    delete: 'devices.inventory.delete',
    commands: 'devices.commands.edit',
  },

  enrollment: {
    view: 'devices.enrollment.view',
    manage: 'devices.enrollment.edit',
  },

  policies: {
    view: 'policies.catalog.view',
    manage: 'policies.catalog.edit',
  },

  applications: {
    view: 'policies.apps.view',
    manage: 'policies.apps.edit',
  },

  compliance: {
    view: 'policies.compliance.view',
  },

  security: {
    view: 'policies.security.view',
  },

  kiosk: {
    view: 'android.kiosk.view',
    manage: 'android.kiosk.edit',
  },

  geofencing: {
    view: 'android.geofencing.view',
    manage: 'android.geofencing.edit',
    delete: 'android.geofencing.delete',
  },

  androidEnterprise: {
    view: 'android.enterprise.view',
    manage: 'android.enterprise.edit',
    delete: 'android.enterprise.delete',
    actions: 'android.actions.edit',
  },

  remote: {
    view: 'remote.sessions.view',
    manage: 'remote.sessions.edit',
    elevate: 'remote.elevation.edit',
  },

  reports: {
    view: 'reports.general.view',
    export: 'reports.export.view',
  },

  users: {
    view: 'settings.users.view',
    manage: 'settings.users.edit',
  },

  roles: {
    view: 'settings.roles.view',
    manage: 'settings.roles.edit',
  },

  audit: {
    view: 'settings.audit.view',
  },

  helpdesk: {
    view: 'helpdesk.tickets.view',
    manage: 'helpdesk.administration.edit',
    tickets: {
      view: 'helpdesk.tickets.view',
      create: 'helpdesk.requests.edit',
      assign: 'helpdesk.assignment.edit',
      comment: 'helpdesk.replies.edit',
      close: 'helpdesk.closure.edit',
    },
  },

  settings: {
    view: 'settings.general.view',
    manage: 'settings.general.edit',
  },

  /* ITAM: deben coincidir con PermissionCodes.Inventory y PermissionCatalog. */
  inventory: {
    workspace: 'inventory.workspace.view',
    view: 'inventory.operations.view',
    manage: 'inventory.operations.edit',
    dashboard: 'inventory.dashboard.view',
    reportsView: 'inventory.reports.view',
    reportsExport: 'inventory.export.view',
    assetsView: 'inventory.assets.view',
    assetsManage: 'inventory.assets.edit',
    assetsDelete: 'inventory.assets.delete',
    deliveries: 'inventory.deliveries.view',
    returns: 'inventory.returns.view',
    receptions: 'inventory.receptions.view',
    employees: 'inventory.employees.view',
    employeesDelete: 'inventory.employees.delete',
    sessions: 'inventory.sessions.view',
    counts: 'inventory.counts.view',
    history: 'inventory.history.view',
    catalogsView: 'inventory.catalogs.view',
    catalogsManage: 'inventory.catalogs.edit',
    catalogsDelete: 'inventory.catalogs.delete',
  },
} as const

export type PermissionCatalog = typeof Permissions

/*
 * Acceso al modulo de Inventario: SOLO permisos de inventario. Antes la
 * ruta y la tarjeta aceptaban dashboard.view o workspace.*.view, por lo
 * que cualquier usuario veia el modulo.
 */
export const INVENTORY_ACCESS_PERMISSIONS: readonly string[] = [
  Permissions.inventory.workspace,
  Permissions.inventory.view,
  Permissions.inventory.manage,
  Permissions.inventory.dashboard,
  Permissions.inventory.reportsView,
  Permissions.inventory.reportsExport,
  Permissions.inventory.assetsView,
  Permissions.inventory.assetsManage,
  Permissions.inventory.assetsDelete,
  Permissions.inventory.deliveries,
  Permissions.inventory.returns,
  Permissions.inventory.receptions,
  Permissions.inventory.employees,
  Permissions.inventory.employeesDelete,
  Permissions.inventory.sessions,
  Permissions.inventory.counts,
  Permissions.inventory.history,
  Permissions.inventory.catalogsView,
  Permissions.inventory.catalogsManage,
  Permissions.inventory.catalogsDelete,
]
