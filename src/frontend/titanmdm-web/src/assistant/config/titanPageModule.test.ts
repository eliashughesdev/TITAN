import { describe, expect, it } from 'vitest'

import { resolvePageContext } from './titanPageModule'

describe('resolvePageContext', () => {
  it.each([
    ['/', 'dashboard'],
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

  it('nunca confunde inventario o Android con mesa de ayuda', () => {
    for (const path of ['/inventory', '/android/control-center', '/fleet-map']) {
      expect(resolvePageContext(path).module).not.toBe('helpdesk')
    }
  })
})
