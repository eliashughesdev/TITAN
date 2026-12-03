import {
  BarChart3,
  Building2,
  ClipboardList,
  Command,
  Cog,
  FileBarChart,
  Headphones,
  Inbox,
  LayoutDashboard,
  LayoutGrid,
  MapPin,
  MapPinned,
  Monitor,
  Package,
  Plus,
  ScrollText,
  Settings,
  Shield,
  Smartphone,
  UserRound,
  Users,
  Workflow,
  type LucideIcon,
} from 'lucide-react'

import {
  NavLink,
  useLocation,
} from 'react-router-dom'

import {
  useAuth,
} from '../../auth/AuthContext'

import {
  canCreateHelpdeskRequest,
  canManageHelpdesk,
  canUseHelpdeskAnalytics,
  canUseHelpdeskConsole,
  helpdeskPermissions,
} from '../../auth/helpdeskAccess'

import {
  useWorkspace,
} from '../../workspace/WorkspaceContext'

import './ModuleNavigation.css'

interface ModuleLink {
  label: string
  path: string
  icon: LucideIcon
  permissions?: string[]
}

const link = (
  label: string,
  path: string,
  icon: LucideIcon,
  ...permissions: string[]
): ModuleLink => ({
  label,
  path,
  icon,
  permissions,
})

/*
 * ================================================================
 * WINDOWS
 * ================================================================
 */

const windowsLinks:
  ModuleLink[] = [
    link(
      'Resumen',
      '/dashboard?workspace=windows',
      Monitor,
      'dashboard.main.view',
    ),

    link(
      'Dispositivos',
      '/devices?workspace=windows',
      Monitor,
      'devices.inventory.view',
    ),

    link(
      'Grupos',
      '/groups?workspace=windows',
      Users,
      'devices.inventory.view',
    ),

    link(
      'Inscripción',
      '/enrollment?workspace=windows',
      Smartphone,
      'devices.enrollment.view',
    ),

    link(
      'Políticas',
      '/policies?workspace=windows',
      ClipboardList,
      'policies.catalog.view',
    ),

    link(
      'Aplicaciones',
      '/apps?workspace=windows',
      Package,
      'policies.apps.view',
    ),

    link(
      'Seguridad',
      '/security?workspace=windows',
      Shield,
      'policies.security.view',
    ),

    link(
      'Soporte remoto',
      '/remote?workspace=windows',
      Headphones,
      'remote.sessions.view',
    ),

    link(
      'Reportes',
      '/reports?workspace=windows',
      FileBarChart,
      'reports.general.view',
    ),
  ]

/*
 * ================================================================
 * ANDROID
 * ================================================================
 */

const androidLinks:
  ModuleLink[] = [
    link(
      'Resumen',
      '/dashboard?workspace=android',
      BarChart3,
      'dashboard.main.view',
    ),

    link(
      'Dispositivos',
      '/devices?workspace=android',
      Smartphone,
      'devices.inventory.view',
    ),

    link(
      'Inscripción',
      '/enrollment?workspace=android',
      Smartphone,
      'devices.enrollment.view',
    ),

    link(
      'Políticas',
      '/policies?workspace=android',
      ClipboardList,
      'policies.catalog.view',
    ),

    link(
      'Aplicaciones',
      '/apps?workspace=android',
      Package,
      'policies.apps.view',
    ),

    link(
      'Kiosk',
      '/kiosk?workspace=android',
      Cog,
      'android.kiosk.view',
    ),

    link(
      'Titan Launcher',
      '/android/titan-launcher',
      LayoutGrid,
      'android.enterprise.view',
    ),

    link(
      'Centro de Control',
      '/android/control-center?workspace=android',
      Command,
      'android.enterprise.view',
    ),

    link(
      'Geofencing',
      '/geofencing?workspace=android',
      MapPin,
      'android.geofencing.view',
    ),

    link(
      'Mapa de Flota',
      '/fleet-map?workspace=android',
      MapPinned,
      'android.geofencing.view',
    ),
  ]

/*
 * ================================================================
 * HELPDESK REQUESTER
 * ================================================================
 */

const requesterLinks:
  ModuleLink[] = [
    link(
      'Mis solicitudes',
      '/my-support?workspace=helpdesk',
      Inbox,
      helpdeskPermissions
        .requestOwnView,
    ),

    link(
      'Crear solicitud',
      '/my-support/new?workspace=helpdesk',
      Plus,
      helpdeskPermissions
        .requestCreate,
    ),
  ]

/*
 * ================================================================
 * HELPDESK TIC
 * ================================================================
 */

const helpdeskOperationLinks:
  ModuleLink[] = [
    link(
      'Mi trabajo',
      '/helpdesk?workspace=helpdesk',
      ClipboardList,
      helpdeskPermissions
        .inboxMyWork,
    ),

    link(
      'Sin asignar',
      '/helpdesk?view=unassigned&workspace=helpdesk',
      Inbox,
      helpdeskPermissions
        .inboxUnassigned,
    ),

    link(
      'Todos',
      '/helpdesk?view=all&workspace=helpdesk',
      ClipboardList,
      helpdeskPermissions
        .inboxAll,
    ),

    link(
      'Kanban',
      '/helpdesk?view=kanban&workspace=helpdesk',
      Workflow,
      helpdeskPermissions
        .kanbanView,
    ),

    link(
      'Mis solicitudes',
      '/my-support?workspace=helpdesk',
      UserRound,
      helpdeskPermissions
        .requestOwnView,
    ),
  ]

const helpdeskAdminEntry:
  ModuleLink[] = [
    link(
      'Administración',
      '/helpdesk/admin?workspace=helpdesk',
      Settings,
      helpdeskPermissions
        .adminAccess,
    ),
  ]

/*
 * ================================================================
 * ADMINISTRATION
 * ================================================================
 */

const adminLinks:
  ModuleLink[] = [
    link(
      'General',
      '/settings?workspace=administration',
      Settings,
      'settings.general.view',
    ),

    link(
      'Usuarios',
      '/users?workspace=administration',
      Users,
      'settings.users.view',
    ),

    link(
      'Roles',
      '/roles?workspace=administration',
      Shield,
      'settings.roles.view',
    ),

    link(
      'Localidades',
      '/sites?workspace=administration',
      Building2,
      'settings.sites.view',
    ),

    link(
      'Auditoría',
      '/audit?workspace=administration',
      ScrollText,
      'settings.audit.view',
    ),
  ]

export function ModuleNavigation() {
  const {
    hasPermission,
  } =
    useAuth()

  const {
    activeWorkspaceId,
  } =
    useWorkspace()

  const location =
    useLocation()

  /*
   * Ponches posee navegación independiente.
   */

  if (
    location.pathname ===
      '/ponches'
    ||
    location.pathname
      .startsWith(
        '/ponches/',
      )
  ) {
    return null
  }

  const staff =
    canUseHelpdeskConsole(
      hasPermission,
    )

  const analytics =
    canUseHelpdeskAnalytics(
      hasPermission,
    )

  const helpdeskAdmin =
    canManageHelpdesk(
      hasPermission,
    )

  /*
   * ============================================================
   * WORKSPACE
   * ============================================================
   */

  const workspace =
    location.pathname
      .startsWith(
        '/my-support',
      )
    ||
    location.pathname
      .startsWith(
        '/helpdesk',
      )
      ? 'helpdesk'
      : (
          location.pathname
            .startsWith(
              '/sites',
            )
          ||
          location.pathname
            .startsWith(
              '/users',
            )
          ||
          location.pathname
            .startsWith(
              '/roles',
            )
          ||
          location.pathname
            .startsWith(
              '/settings',
            )
          ||
          location.pathname
            .startsWith(
              '/audit',
            )
        )
        ? 'administration'
        : activeWorkspaceId

  let title =
    ''

  let links:
    ModuleLink[] = []

  /*
   * ============================================================
   * WINDOWS
   * ============================================================
   */

  if (
    workspace ===
      'windows'
  ) {
    if (
      !hasPermission(
        'devices.workspace.view',
      )
    ) {
      return null
    }

    title =
      'Windows'

    links =
      windowsLinks
  }

  /*
   * ============================================================
   * ANDROID
   * ============================================================
   */

  else if (
    workspace ===
      'android'
  ) {
    if (
      !hasPermission(
        'android.workspace.view',
      )
    ) {
      return null
    }

    title =
      'Android'

    links =
      androidLinks
  }

  /*
   * ============================================================
   * ADMINISTRATION
   * ============================================================
   */

  else if (
    workspace ===
      'administration'
  ) {
    if (
      !hasPermission(
        'settings.workspace.view',
      )
    ) {
      return null
    }

    title =
      'Configuración'

    links =
      adminLinks
  }

  /*
   * ============================================================
   * HELPDESK
   * ============================================================
   */

  else if (
    workspace ===
      'helpdesk'
  ) {
    const canEnterHelpdesk =
      hasPermission(
        'helpdesk.workspace.view',
      )
      ||
      staff
      ||
      canCreateHelpdeskRequest(
        hasPermission,
      )

    if (
      !canEnterHelpdesk
    ) {
      return null
    }

    /*
     * COLABORADOR
     */

    if (
      !staff
    ) {
      title =
        'Mesa de ayuda'

      links =
        requesterLinks
    }

    /*
     * TIC
     */

    if (
      staff
    ) {
      title =
        'Mesa de ayuda · TIC'

      links = [
        ...helpdeskOperationLinks,

        ...(
          analytics
            ? [
                link(
                  'Analítica',
                  '/helpdesk/analytics?workspace=helpdesk',
                  LayoutDashboard,
                ),
              ]
            : []
        ),

        ...(
          helpdeskAdmin
            ? helpdeskAdminEntry
            : []
        ),
      ]
    }
  }

  /*
   * ============================================================
   * FUNCTIONAL PERMISSIONS
   * ============================================================
   */

  const visible =
    links.filter(
      item =>
        !item.permissions
          ?.length
        ||
        item.permissions
          .some(
            permission =>
              hasPermission(
                permission,
              ),
          ),
    )

  /*
   * Requester puede tener Create
   * aunque no tenga requestOwnView.
   */

  if (
    workspace ===
      'helpdesk'
    &&
    !staff
    &&
    canCreateHelpdeskRequest(
      hasPermission,
    )
    &&
    !visible.some(
      item =>
        item.path.startsWith(
          '/my-support/new',
        ),
    )
  ) {
    visible.push(
      requesterLinks[1],
    )
  }

  if (
    visible.length ===
    0
  ) {
    return null
  }

  /*
   * ============================================================
   * RENDER
   * ============================================================
   */

  return (
    <nav
      className="module-navigation"
      aria-label={
        `Opciones de ${title}`
      }
    >
      <span
        className="module-navigation__title"
      >
        {title}
      </span>

      <div
        className="module-navigation__links"
      >
        {visible.map(
          item => {
            const Icon =
              item.icon

            const [
              basePath,
              queryString,
            ] =
              item.path.split(
                '?',
              )

            const query =
              new URLSearchParams(
                queryString ??
                '',
              )

            const itemView =
              query.get(
                'view',
              )

            const currentView =
              new URLSearchParams(
                location.search,
              ).get(
                'view',
              )

            const helpdeskInboxActive =
              basePath ===
                '/helpdesk'
              &&
              location.pathname ===
                '/helpdesk'
              &&
              (
                itemView
                  ? currentView ===
                      itemView
                  : !currentView
                    ||
                    currentView ===
                      'mine'
              )

            const active =
              helpdeskInboxActive
              ||
              (
                basePath !==
                  '/helpdesk'
                &&
                location.pathname ===
                  basePath
              )
              ||
              (
                basePath ===
                  '/helpdesk/admin'
                &&
                location.pathname
                  .startsWith(
                    '/helpdesk/admin',
                  )
              )
              ||
              (
                basePath ===
                  '/helpdesk/analytics'
                &&
                (
                  location.pathname
                    .startsWith(
                      '/helpdesk/analytics',
                    )
                  ||
                  location.pathname
                    .startsWith(
                      '/helpdesk/centro/kpis',
                    )
                  ||
                  location.pathname
                    .startsWith(
                      '/helpdesk/reportes',
                    )
                  ||
                  location.pathname
                    .startsWith(
                      '/helpdesk/seguimiento',
                    )
                )
              )

            return (
              <NavLink
                key={
                  item.path
                }
                to={
                  item.path
                }
                end
                className={
                  active
                    ? 'module-navigation__link module-navigation__link--active'
                    : 'module-navigation__link'
                }
              >
                <Icon
                  size={15}
                />

                {item.label}
              </NavLink>
            )
          },
        )}
      </div>
    </nav>
  )
}
