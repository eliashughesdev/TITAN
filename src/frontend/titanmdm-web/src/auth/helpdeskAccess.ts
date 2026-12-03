export const helpdeskPermissions = {
  portalAccess: 'helpdesk.portal.view',

  agentAccess: 'helpdesk.console.view',

  adminAccess: 'helpdesk.administration.view',

  requestCreate: 'helpdesk.requests.edit',

  requestOwnView: 'helpdesk.requests.view',

  requestOwnComment: 'helpdesk.requests.edit',

  requestOwnReopen: 'helpdesk.requests.edit',

  inboxMyWork: 'helpdesk.my-work.view',

  inboxUnassigned: 'helpdesk.unassigned.view',

  inboxAll: 'helpdesk.all-tickets.view',

  kanbanView: 'helpdesk.kanban.view',

  ticketDetails: 'helpdesk.tickets.view',

  ticketComment: 'helpdesk.replies.edit',

  ticketInternalNote: 'helpdesk.internal-notes.edit',

  ticketTake: 'helpdesk.self-assignment.edit',

  ticketAssign: 'helpdesk.assignment.edit',

  ticketTransition: 'helpdesk.status.edit',

  ticketResolve: 'helpdesk.resolution.edit',

  ticketClose: 'helpdesk.closure.edit',

  ticketReopen: 'helpdesk.reopen.edit',

  slaView: 'helpdesk.sla.view',

  slaManage: 'helpdesk.sla.edit',

  kpiView: 'helpdesk.kpi.view',

  analyticsView: 'helpdesk.analytics.view',

  reportsView: 'helpdesk.reports.view',

  reportsExport: 'helpdesk.export.view',

  sitesView: 'helpdesk.sites.view',

  sitesManage: 'helpdesk.sites.edit',

  groupsView: 'helpdesk.groups.view',

  groupsManage: 'helpdesk.groups.edit',

  techniciansView: 'helpdesk.technicians.view',

  techniciansManage: 'helpdesk.technicians.edit',

  schedulesView: 'helpdesk.schedules.view',

  schedulesManage: 'helpdesk.schedules.edit',

  categoriesView: 'helpdesk.categories.view',

  categoriesManage: 'helpdesk.categories.edit',

  templatesView: 'helpdesk.templates.view',

  templatesManage: 'helpdesk.templates.edit',

  automationView: 'helpdesk.automation.view',

  automationManage: 'helpdesk.automation.edit',

  mailView: 'helpdesk.mail.view',

  mailManage: 'helpdesk.mail.edit',
} as const

export const legacyHelpdeskPermissions = {
  view: 'helpdesk.tickets.view',

  manage: 'helpdesk.administration.edit',

  ticketView: 'helpdesk.tickets.view',

  ticketCreate: 'helpdesk.requests.edit',

  ticketAssign: 'helpdesk.assignment.edit',

  ticketComment: 'helpdesk.replies.edit',

  ticketClose: 'helpdesk.closure.edit',
} as const

type PermissionEvaluator =
  (
    permission: string,
  ) => boolean

/*
 * ============================================================
 * PORTAL DEL COLABORADOR
 * ============================================================
 */

export function canUseHelpdeskPortal(
  hasPermission:
    PermissionEvaluator,
): boolean {
  return (
    hasPermission(
      helpdeskPermissions.portalAccess,
    )
    ||
    hasPermission(
      helpdeskPermissions.requestCreate,
    )
    ||
    hasPermission(
      helpdeskPermissions.requestOwnView,
    )
    ||
    hasPermission(
      legacyHelpdeskPermissions.ticketCreate,
    )
  )
}

export function canCreateHelpdeskRequest(
  hasPermission:
    PermissionEvaluator,
): boolean {
  return (
    hasPermission(
      helpdeskPermissions.requestCreate,
    )
    ||
    hasPermission(
      legacyHelpdeskPermissions.ticketCreate,
    )
  )
}

export function canViewOwnHelpdeskRequests(
  hasPermission:
    PermissionEvaluator,
): boolean {
  return (
    hasPermission(
      helpdeskPermissions.requestOwnView,
    )
    ||
    hasPermission(
      helpdeskPermissions.portalAccess,
    )
    ||
    hasPermission(
      legacyHelpdeskPermissions.ticketCreate,
    )
  )
}

/*
 * ============================================================
 * CONSOLA TIC
 *
 * IMPORTANTE:
 * tener tickets.view o helpdesk.view NO convierte a alguien
 * automáticamente en agente.
 *
 * La puerta principal es helpdesk.agent.access.
 * Mantenemos helpdesk.manage como compatibilidad administrativa.
 * ============================================================
 */

export function canUseHelpdeskConsole(
  hasPermission:
    PermissionEvaluator,
): boolean {
  return (
    hasPermission(
      helpdeskPermissions.agentAccess,
    )
    ||
    hasPermission(
      helpdeskPermissions.adminAccess,
    )
    ||
    hasPermission(
      legacyHelpdeskPermissions.manage,
    )
  )
}

/*
 * ============================================================
 * ANALÍTICA
 * ============================================================
 */

export function canUseHelpdeskAnalytics(
  hasPermission:
    PermissionEvaluator,
): boolean {
  return (
    hasPermission(
      helpdeskPermissions.kpiView,
    )
    ||
    hasPermission(
      helpdeskPermissions.analyticsView,
    )
    ||
    hasPermission(
      helpdeskPermissions.reportsView,
    )
    ||
    hasPermission(
      helpdeskPermissions.slaView,
    )
    ||
    hasPermission(
      helpdeskPermissions.adminAccess,
    )
  )
}

/*
 * ============================================================
 * ADMINISTRACIÓN
 * ============================================================
 */

export function canManageHelpdesk(
  hasPermission:
    PermissionEvaluator,
): boolean {
  return (
    hasPermission(
      helpdeskPermissions.adminAccess,
    )
    ||
    hasPermission(
      legacyHelpdeskPermissions.manage,
    )
    ||
    hasPermission(
      'settings.general.edit',
    )
  )
}

/*
 * ============================================================
 * LANDING
 * ============================================================
 */

export function resolveHelpdeskLandingPath(
  hasPermission:
    PermissionEvaluator,
): string {
  if (
    canUseHelpdeskConsole(
      hasPermission,
    )
  ) {
    return (
      '/helpdesk' +
      '?workspace=helpdesk'
    )
  }

  return (
    '/my-support' +
    '?workspace=helpdesk'
  )
}