import type { TitanPageContext } from '../context/TitanAssistantContext'

/**
 * Traduce la ruta actual al módulo que conoce Titan (claves de
 * AssistantModuleCatalog en el backend). Así Titan sabe en qué
 * pantalla está el usuario y no asume, por ejemplo, mesa de ayuda.
 */
export function resolvePageContext(
  pathname: string,
  search = '',
): TitanPageContext {
  const segments =
    pathname
      .split('/')
      .filter(Boolean)

  // "/" es Inicio (Titan Workspace, selector de módulos), no el Dashboard.
  if (segments.length === 0) {
    return {
      pathname,
      module: 'home',
    }
  }

  const [module, entityId] =
    segments

  switch (module) {
    case 'dashboard':
      return {
        pathname,
        module: 'dashboard',
      }

    case 'devices':
      return entityId
        ? {
            pathname,
            module: 'device-detail',
            entityType: 'device',
            entityId,
          }
        : {
            pathname,
            module: 'devices',
          }

    case 'groups':
      return {
        pathname,
        module: 'groups',
      }

    case 'enrollment':
      return {
        pathname,
        module: 'enrollment',
      }

    case 'policies':
      return entityId
        ? {
            pathname,
            module: 'policy-editor',
            entityType: 'policy',
            entityId:
              entityId === 'new'
                ? undefined
                : entityId,
          }
        : {
            pathname,
            module: 'policies',
          }

    case 'apps':
      return {
        pathname,
        module: 'apps',
      }

    case 'security':
      return {
        pathname,
        module: 'security',
      }

    case 'compliance':
      return {
        pathname,
        module: 'compliance',
      }

    case 'kiosk':
      return {
        pathname,
        module: 'kiosk',
      }

    case 'geofencing':
      return {
        pathname,
        module: 'geofencing',
      }

    case 'automation':
      return {
        pathname,
        module: 'automation',
      }

    case 'remote':
      return {
        pathname,
        module: 'remote',
      }

    case 'reports':
      return {
        pathname,
        module: 'reports',
      }

    case 'audit':
      return {
        pathname,
        module: 'audit',
      }

    case 'users':
      return {
        pathname,
        module: 'users',
      }

    case 'roles':
      return {
        pathname,
        module: 'roles',
      }

    case 'settings':
      return {
        pathname,
        module:
          entityId === 'ai-providers'
            ? 'ai-settings'
            : 'settings',
      }

    case 'sites':
      return {
        pathname,
        module: 'sites',
      }

    case 'helpdesk':
      return {
        pathname,
        module: 'helpdesk',
      }

    case 'my-support':
      return {
        pathname,
        module: 'my-support',
      }

    case 'inventory': {
      const section =
        new URLSearchParams(search).get('section') ?? undefined

      return {
        pathname,
        module: 'inventory',
        ...(section && /^[a-z-]{1,40}$/.test(section)
          ? { section }
          : {}),
      }
    }

    case 'ponches':
      return {
        pathname,
        module: 'ponches',
      }

    case 'fleet-map':
      return {
        pathname,
        module: 'fleet-map',
      }

    case 'android':
      return {
        pathname,
        module:
          entityId === 'titan-launcher'
            ? 'android-launcher'
            : 'android-control',
      }

    default:
      return {
        pathname,
        module: 'unknown',
      }
  }
}

/**
 * Ruta que se envía a Titan: incluye la sección (Inventario usa
 * ?section=) como /inventory/<sección> para que sepa en qué pantalla está.
 */
export function titanRouteOf(page: TitanPageContext): string {
  return page.section
    ? `${page.pathname.replace(/\/$/, '')}/${page.section}`
    : page.pathname
}
