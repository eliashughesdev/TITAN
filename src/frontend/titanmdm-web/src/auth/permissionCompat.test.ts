import { describe, expect, it } from 'vitest'

import { ALL_PERMISSION_CODES } from './permissionCatalog.generated'
import { Permissions } from './permissions'
import { helpdeskPermissions } from './helpdeskAccess'
import {
  effectivePermissions,
  isSuperAdminRole,
  withEffectivePermissions,
} from './permissionCompat'

function collectCodes(value: unknown, into: string[] = []): string[] {
  if (typeof value === 'string') {
    into.push(value)
  } else if (value && typeof value === 'object') {
    for (const item of Object.values(value)) {
      collectCodes(item, into)
    }
  }

  return into
}

describe('SuperAdmin', () => {
  it.each(['SuperAdmin', 'superadmin', 'Super Admin', ' super_admin ', 'SUPER-ADMIN'])(
    '%s recibe todos los módulos y Configuración',
    role => {
      const permissions = effectivePermissions([], [role])

      expect(permissions).toHaveLength(ALL_PERMISSION_CODES.length)
      expect(permissions).toContain(Permissions.settings.view)
      expect(permissions).toContain(Permissions.roles.manage)
      expect(permissions).toContain(Permissions.workspace.administration.view)
      expect(permissions).toContain(Permissions.devices.view)
      expect(permissions).toContain(Permissions.inventory.workspace)
    },
  )

  it('no confunde otros roles con SuperAdmin', () => {
    expect(isSuperAdminRole('Super Administrador')).toBe(false)
    expect(isSuperAdminRole('TIC Cisa')).toBe(false)
    expect(isSuperAdminRole(undefined)).toBe(false)
  })

  it('cada permiso que la interfaz consulta existe en el catálogo', () => {
    const catalog = new Set(ALL_PERMISSION_CODES)
    const used = [...collectCodes(Permissions), ...collectCodes(helpdeskPermissions)]

    expect(used.filter(code => !catalog.has(code))).toEqual([])
  })
})

describe('backend anterior (códigos heredados)', () => {
  it('reproduce el caso real: SuperAdmin con códigos heredados ve todo', () => {
    const user = withEffectivePermissions({
      permissions: ['devices.view', 'settings.manage', 'inventory.assets.view'],
      roles: ['SuperAdmin'],
    })

    expect(user.permissions).toContain('settings.general.edit')
    expect(user.permissions).toHaveLength(ALL_PERMISSION_CODES.length)
  })

  it('traduce los permisos de un usuario normal sin perder accesos', () => {
    const permissions = effectivePermissions(
      ['devices.view', 'tickets.comment', 'inventory.catalogs.manage', 'workspace.helpdesk.view'],
      ['TIC Cisa'],
    )

    expect(permissions).toEqual([
      'devices.inventory.view',
      'helpdesk.replies.edit',
      'helpdesk.workspace.view',
      'inventory.catalogs.delete',
      'inventory.catalogs.edit',
      'inventory.catalogs.view',
    ])
  })

  it('los códigos ya canónicos pasan intactos', () => {
    expect(effectivePermissions(['settings.users.view'], ['TI'])).toEqual(['settings.users.view'])
  })

  it('retira solo los permisos fantasma', () => {
    expect(effectivePermissions(['helpdesk.workflows.view', 'devices.create'], ['TI'])).toEqual([])
  })
})
