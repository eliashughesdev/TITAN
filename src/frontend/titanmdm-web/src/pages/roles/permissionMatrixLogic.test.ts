import { describe, expect, it } from 'vitest'

import type { PermissionModule, PermissionResource } from '../../api/rolesApi'

import {
  countSelected,
  matchesFilter,
  selectionState,
  toggleModule,
  toggleResourceAction,
} from './permissionMatrixLogic'

const assets: PermissionResource = {
  resource: 'assets',
  name: 'Activos',
  description: 'Activos, depreciación y códigos QR.',
  actions: [
    { action: 'view', id: 'v', code: 'inventory.assets.view', description: '' },
    { action: 'edit', id: 'e', code: 'inventory.assets.edit', description: '' },
    { action: 'delete', id: 'd', code: 'inventory.assets.delete', description: '' },
  ],
}

const exportOnly: PermissionResource = {
  resource: 'export',
  name: 'Exportación',
  description: 'Excel y PDF.',
  actions: [
    { action: 'view', id: 'x', code: 'inventory.export.view', description: '' },
  ],
}

const commands: PermissionResource = {
  resource: 'commands',
  name: 'Comandos remotos',
  description: '',
  actions: [
    { action: 'edit', id: 'c', code: 'devices.commands.edit', description: '' },
  ],
}

const inventory: PermissionModule = {
  module: 'inventory',
  name: 'Inventario (ITAM)',
  description: '',
  resources: [assets, exportOnly],
}

describe('permission matrix dependencies', () => {
  it('marks view when edit or delete is checked', () => {
    expect([...toggleResourceAction(new Set(), assets, 'edit', true)].sort()).toEqual(['e', 'v'])
    expect([...toggleResourceAction(new Set(), assets, 'delete', true)].sort()).toEqual(['d', 'v'])
  })

  it('clears edit and delete when view is unchecked', () => {
    const next = toggleResourceAction(new Set(['v', 'e', 'd', 'x']), assets, 'view', false)

    expect([...next]).toEqual(['x'])
  })

  it('unchecking edit keeps view', () => {
    const next = toggleResourceAction(new Set(['v', 'e']), assets, 'edit', false)

    expect([...next]).toEqual(['v'])
  })

  it('resources without view do not gain a dependency', () => {
    expect([...toggleResourceAction(new Set(), commands, 'edit', true)]).toEqual(['c'])
  })

  it('ignores actions that do not apply to the resource', () => {
    expect(toggleResourceAction(new Set(), exportOnly, 'delete', true).size).toBe(0)
  })
})

describe('module master selector', () => {
  it('selects and clears the whole module', () => {
    const all = toggleModule(new Set(['other']), inventory, true)

    expect([...all].sort()).toEqual(['d', 'e', 'other', 'v', 'x'])
    expect([...toggleModule(all, inventory, false)]).toEqual(['other'])
  })

  it('reports none / some / all', () => {
    const ids = ['v', 'e', 'd', 'x']

    expect(selectionState(new Set(), ids)).toBe('none')
    expect(selectionState(new Set(['v']), ids)).toBe('some')
    expect(selectionState(new Set(ids), ids)).toBe('all')
    expect(countSelected(new Set(['v', 'x', 'zz']), inventory)).toBe(2)
  })
})

describe('filter', () => {
  it('matches names ignoring accents and case', () => {
    expect(matchesFilter(exportOnly, inventory, 'exportacion')).toBe(true)
    expect(matchesFilter(assets, inventory, 'INVENTARIO')).toBe(true)
    expect(matchesFilter(assets, inventory, 'assets.delete')).toBe(true)
    expect(matchesFilter(assets, inventory, 'ponches')).toBe(false)
  })
})
