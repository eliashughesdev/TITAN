import {
  AppWindow,
  ClipboardCheck,
  FileBarChart,
  Home,
  MapPinned,
  MonitorSmartphone,
  Network,
  PackageOpen,
  PanelsTopLeft,
  RadioTower,
  ScrollText,
  Settings,
  ShieldCheck,
  Smartphone,
  UserCog,
  Users,
  Workflow,
  Headphones,
  Inbox,
  type LucideIcon,
} from 'lucide-react'

export interface NavigationItem {
  label: string

  path: string

  /*
   * Si no existe permission,
   * cualquier usuario autenticado
   * podrá visualizar el elemento.
   */
  permission?: string

  icon: LucideIcon
}

export const navigationItems:
  NavigationItem[] = [
    {
      label:
        'Inicio',

      path:
        '/',

      icon:
        Home,
    },

    {
      label:
        'Dashboard',

      path:
        '/dashboard',

      permission:
        'dashboard.main.view',

      icon:
        PanelsTopLeft,
    },

    {
      label:
        'Dispositivos',

      path:
        '/devices',

      permission:
        'devices.inventory.view',

      icon:
        MonitorSmartphone,
    },

    {
      label:
        'Grupos y Flota',

      path:
        '/groups',

      permission:
        'devices.inventory.view',

      icon:
        Network,
    },

    {
      label:
        'Inscripción',

      path:
        '/enrollment',

      permission:
        'devices.enrollment.view',

      icon:
        Smartphone,
    },

    {
      label:
        'Políticas',

      path:
        '/policies',

      permission:
        'policies.catalog.view',

      icon:
        ClipboardCheck,
    },

    {
      label:
        'Aplicaciones',

      path:
        '/apps',

      permission:
        'policies.apps.view',

      icon:
        AppWindow,
    },

    {
      label:
        'Seguridad',

      path:
        '/security',

      permission:
        'policies.security.view',

      icon:
        ShieldCheck,
    },

    {
      label:
        'Cumplimiento',

      path:
        '/compliance',

      permission:
        'policies.compliance.view',

      icon:
        PanelsTopLeft,
    },

    {
      label:
        'Kiosk',

      path:
        '/kiosk',

      permission:
        'android.kiosk.view',

      icon:
        PackageOpen,
    },

    {
      label:
        'Geofencing',

      path:
        '/geofencing',

      permission:
        'android.geofencing.view',

      icon:
        MapPinned,
    },

    {
      label:
        'Automatización',

      path:
        '/automation',

      permission:
        'devices.commands.edit',

      icon:
        Workflow,
    },

    {
      label:
        'Soporte remoto',

      path:
        '/remote',

      permission:
        'remote.sessions.view',

      icon:
        RadioTower,
    },
    {
  label: 'Mesa de ayuda',
  path: '/helpdesk?workspace=helpdesk',
  permission: 'helpdesk.tickets.view',
  icon: Headphones,
},
{
  label: 'Operación de la mesa',
  path: '/helpdesk/operations?workspace=helpdesk',
  permission: 'helpdesk.administration.edit',
  icon: MapPinned,
},
{
  label: 'Mis solicitudes',
  path: '/my-support',
  icon: Inbox,
},

    {
      label:
        'Reportes',

      path:
        '/reports',

      permission:
        'reports.general.view',

      icon:
        FileBarChart,
    },

    {
      label:
        'Auditoría',

      path:
        '/audit',

      permission:
        'settings.audit.view',

      icon:
        ScrollText,
    },

    {
      label:
        'Usuarios',

      path:
        '/users',

      permission:
        'settings.users.view',

      icon:
        Users,
    },

    {
      label:
        'Roles',

      path:
        '/roles',

      permission:
        'settings.roles.view',

      icon:
        UserCog,
    },

    {
      label:
        'Configuración',

      path:
        '/settings',

      permission:
        'settings.general.view',

      icon:
        Settings,
    },
  ]