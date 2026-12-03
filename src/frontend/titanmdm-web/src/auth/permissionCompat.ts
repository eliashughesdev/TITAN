import {
  ALL_PERMISSION_CODES,
  IMPLIED_VIEW,
  LEGACY_PERMISSION_MAP,
} from './permissionCatalog.generated'

/*
 * Permisos efectivos del usuario en el frontend (espejo de
 * PermissionCatalog.EffectivePermissions en el backend):
 *
 *  - SuperAdmin (cualquier variante: "Super Admin", "super_admin"...)
 *    recibe el 100 % del catálogo: todos los módulos, vistas y
 *    Configuración.
 *  - Los códigos heredados que aún envíe un backend anterior se
 *    traducen al catálogo canónico, de modo que una diferencia de
 *    versión entre :3020 y :8020 nunca vuelve a ocultar módulos.
 *
 * Solo afecta a la interfaz: el backend sigue validando cada acción.
 */

export function isSuperAdminRole(role: string | null | undefined): boolean {
  return (role ?? '').replace(/[^a-z0-9]/gi, '').toLowerCase() === 'superadmin'
}

export function effectivePermissions(
  permissions: readonly string[],
  roles: readonly string[],
): string[] {
  if (roles.some(isSuperAdminRole)) {
    return [...ALL_PERMISSION_CODES]
  }

  const result = new Set<string>()

  for (const raw of permissions) {
    const code = raw.trim().toLowerCase()
    // Códigos desconocidos (p. ej. de un backend más nuevo) se conservan.
    const targets = LEGACY_PERMISSION_MAP[code] ?? [code]

    for (const target of targets) {
      result.add(target)

      const view = IMPLIED_VIEW[target]

      if (view) {
        result.add(view)
      }
    }
  }

  return [...result].sort()
}

export function withEffectivePermissions<
  T extends { permissions: readonly string[]; roles: readonly string[] },
>(user: T): T {
  return {
    ...user,
    permissions: effectivePermissions(user.permissions, user.roles),
  }
}
