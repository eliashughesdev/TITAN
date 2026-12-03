import {
  AppWindow,
  BarChart3,
  Boxes,
  Building2,
  ClipboardCheck,
  CloudCog,
  Factory,
  FileBarChart,
  Gauge,
  Home,
  Inbox,
  LayoutDashboard,
  LayoutGrid,
  Map,
  MapPin,
  MapPinned,
  Monitor,
  MonitorSmartphone,
  Network,
  PackageOpen,
  RadioTower,
  RotateCcw,
  ScanLine,
  ScrollText,
  Settings,
  ShieldCheck,
  Smartphone,
  Tags,
  Truck,
  UserCog,
  Users,
  Workflow,
  Wrench,
  type LucideIcon,
} from 'lucide-react'

import type { TitanModuleId } from './moduleRegistry'

export interface WorkspaceNavigationItem {
  label: string
  path: string
  permission?: string
  icon: LucideIcon
}

const item = (
  label: string,
  path: string,
  icon: LucideIcon,
  permission?: string,
): WorkspaceNavigationItem => ({
  label,
  path,
  icon,
  permission,
})

export const globalNavigation: WorkspaceNavigationItem[] = [
  item('Titan Workspace', '/', Home),
  item('Mis solicitudes', '/my-support', Inbox),
]

const windowsNavigation: WorkspaceNavigationItem[] = [
  item('Dashboard', '/dashboard?workspace=windows', Gauge, 'dashboard.main.view'),
  item('Dispositivos', '/devices?platform=Windows&workspace=windows', MonitorSmartphone, 'devices.inventory.view'),
  item('Grupos y Flota', '/groups?workspace=windows', Network, 'devices.inventory.view'),
  item('Inscripción', '/enrollment?workspace=windows', Smartphone, 'devices.enrollment.view'),
  item('Políticas', '/policies?workspace=windows', ClipboardCheck, 'policies.catalog.view'),
  item('Seguridad', '/security?workspace=windows', ShieldCheck, 'policies.security.view'),
  item('Cumplimiento', '/compliance?workspace=windows', ShieldCheck, 'policies.compliance.view'),
  item('Automatización', '/automation?workspace=windows', Workflow, 'devices.commands.edit'),
  item('Soporte remoto', '/remote?workspace=windows', RadioTower, 'remote.sessions.view'),
  item('Reportes', '/reports?workspace=windows', FileBarChart, 'reports.general.view'),
]

const androidNavigation: WorkspaceNavigationItem[] = [
  item('Dashboard', '/dashboard?workspace=android', Gauge, 'dashboard.main.view'),
  item('Dispositivos', '/devices?platform=Android&workspace=android', Smartphone, 'devices.inventory.view'),
  item('Inscripción', '/enrollment?workspace=android', Smartphone, 'devices.enrollment.view'),
  item('Políticas', '/policies?workspace=android', ClipboardCheck, 'policies.catalog.view'),
  item('Aplicaciones', '/apps?workspace=android', AppWindow, 'policies.apps.view'),
  item('Seguridad', '/security?workspace=android', ShieldCheck, 'policies.security.view'),
  item('Cumplimiento', '/compliance?workspace=android', ShieldCheck, 'policies.compliance.view'),
  item('Kiosk', '/kiosk?workspace=android', PackageOpen, 'android.kiosk.view'),
  item('Titan Launcher', '/android/titan-launcher', LayoutGrid, 'android.enterprise.view'),
  item('Centro de Control', '/android/control-center?workspace=android', Smartphone, 'android.enterprise.view'),
  item('Geofencing', '/geofencing?workspace=android', MapPinned, 'android.geofencing.view'),
  item('Mapa de Flota', '/fleet-map?workspace=android', Map, 'android.geofencing.view'),
  item('Reportes', '/reports?workspace=android', FileBarChart, 'reports.general.view'),
]

const administrationNavigation:
  WorkspaceNavigationItem[] = [
    item(
      'Dashboard general',
      '/dashboard?workspace=global',
      Gauge,
      'dashboard.global.view',
    ),

    item(
      'Usuarios',
      '/users?workspace=administration',
      Users,
      'settings.users.view',
    ),

    item(
      'Roles y permisos',
      '/roles?workspace=administration',
      UserCog,
      'settings.roles.view',
    ),

    item(
      'Localidades',
      '/sites?workspace=administration',
      Building2,
      'settings.sites.view',
    ),

    item(
      'Auditoría',
      '/audit?workspace=administration',
      ScrollText,
      'settings.audit.view',
    ),

    item(
      'Configuración',
      '/settings?workspace=administration',
      Settings,
      'settings.general.view',
    ),
  ]

const helpDeskNavigation: WorkspaceNavigationItem[] = [
  item(
    'Operación de la mesa',
    '/helpdesk/operations?workspace=helpdesk',
    Users,
    'helpdesk.administration.edit',
  ),
  item(
    'Inbox',
    '/helpdesk?workspace=helpdesk',
    Inbox,
    'helpdesk.tickets.view',
  ),
  item(
    'Entra ID',
    '/helpdesk/entra?workspace=helpdesk',
    CloudCog,
    'helpdesk.administration.edit',
  ),
  item(
    'Especialidades',
    '/helpdesk/especialidades?workspace=helpdesk',
    Users,
    'helpdesk.administration.edit',
  ),
]

const navigationByWorkspace:
  Record<TitanModuleId, WorkspaceNavigationItem[]> = {
    windows: windowsNavigation,
    android: androidNavigation,
    administration: administrationNavigation,
    helpdesk: helpDeskNavigation,
    ponches: [],
    inventory: [
      item('Panel Ejecutivo', '/inventory?section=dashboard', LayoutDashboard, 'inventory.dashboard.view'),
      item('Activos Tecnológicos', '/inventory?section=assets', Monitor, 'inventory.assets.view'),
      item('Empleados', '/inventory?section=employees', Users, 'inventory.employees.view'),
      item('Reportes', '/inventory?section=reports', BarChart3, 'inventory.reports.view'),
      item('Entregas', '/inventory?section=deliveries', Truck, 'inventory.deliveries.view'),
      item('Devoluciones', '/inventory?section=returns', RotateCcw, 'inventory.returns.view'),
      item('Recepciones', '/inventory?section=receptions', Inbox, 'inventory.receptions.view'),
      item('Mantenimientos', '/inventory?section=maintenance', Wrench, 'inventory.assets.view'),
      item('Inventario Físico', '/inventory?section=physical', ScanLine, 'inventory.sessions.view'),
      item('Departamentos', '/inventory?section=departments', Building2, 'inventory.operations.view'),
      item('Sucursales', '/inventory?section=branches', Building2, 'inventory.operations.view'),
      item('Ubicaciones', '/inventory?section=locations', MapPin, 'inventory.operations.view'),
      item('Fabricantes', '/inventory?section=manufacturers', Factory, 'inventory.operations.view'),
      item('Modelos', '/inventory?section=models', Boxes, 'inventory.operations.view'),
      item('Categorías', '/inventory?section=categories', Tags, 'inventory.operations.view'),
      item('Proveedores', '/inventory?section=suppliers', Factory, 'inventory.operations.view'),
    ],
  }

export function getWorkspaceNavigation(
  workspaceId: TitanModuleId | null,
): WorkspaceNavigationItem[] {
  return workspaceId
    ? [...globalNavigation, ...navigationByWorkspace[workspaceId]]
    : [...globalNavigation]
}
