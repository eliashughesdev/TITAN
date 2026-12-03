import { describe, expect, it } from 'vitest'

import {
  resolvePageContext,
  titanRouteOf,
} from './titanPageModule'

describe('resolvePageContext', () => {
  it.each([
    ['/', 'home'],
    ['/dashboard', 'dashboard'],
    ['/devices', 'devices'],
    ['/helpdesk', 'helpdesk'],
    ['/helpdesk/tickets/abc', 'helpdesk'],
    ['/helpdesk/centro/kpis', 'helpdesk'],
    ['/my-support', 'my-support'],
    ['/my-support/new', 'my-support'],
    ['/inventory', 'inventory'],
    ['/ponches', 'ponches'],
    ['/fleet-map', 'fleet-map'],
    ['/android/titan-launcher', 'android-launcher'],
    ['/android/control-center', 'android-control'],
    ['/sites', 'sites'],
    ['/settings', 'settings'],
    ['/settings/ai-providers', 'ai-settings'],
    ['/apps', 'apps'],
    ['/remote/viewer', 'remote'],
    ['/algo-nuevo', 'unknown'],
  ])('%s → %s', (path, module) => {
    expect(resolvePageContext(path).module).toBe(module)
  })

  it('identifica el equipo en el detalle', () => {
    expect(resolvePageContext('/devices/d-1/android')).toEqual({
      pathname: '/devices/d-1/android',
      module: 'device-detail',
      entityType: 'device',
      entityId: 'd-1',
    })
  })

  it('Inicio no es el Dashboard', () => {
    expect(resolvePageContext('/').module).toBe('home')
    expect(resolvePageContext('/dashboard', '?workspace=windows').module).toBe('dashboard')
  })

  it('reconoce la sección de Inventario', () => {
    const page = resolvePageContext('/inventory', '?section=assets')

    expect(page).toEqual({
      pathname: '/inventory',
      module: 'inventory',
      section: 'assets',
    })
    expect(titanRouteOf(page)).toBe('/inventory/assets')
  })

  it('descarta secciones con caracteres no válidos', () => {
    const page = resolvePageContext('/inventory', '?section=<x>')

    expect(page.section).toBeUndefined()
    expect(titanRouteOf(page)).toBe('/inventory')
  })

  it('nunca confunde inventario o Android con mesa de ayuda', () => {
    for (const path of ['/inventory', '/android/control-center', '/fleet-map']) {
      expect(resolvePageContext(path).module).not.toBe('helpdesk')
    }
  })
})
