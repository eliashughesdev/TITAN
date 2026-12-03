import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

const css = readFileSync(resolve(__dirname, 'titan-glass-ui.css'), 'utf8')
const main = readFileSync(resolve(__dirname, '../main.tsx'), 'utf8')

/** Reglas (selector + cuerpo) sin comentarios. */
function rules(): { selector: string; body: string }[] {
  const clean = css.replace(/\/\*[\s\S]*?\*\//g, '')
  const found: { selector: string; body: string }[] = []
  const pattern = /([^{}@]+)\{([^{}]*)\}/g
  let match: RegExpExecArray | null

  while ((match = pattern.exec(clean))) {
    found.push({ selector: match[1].trim(), body: match[2] })
  }

  return found
}

describe('Titan Glass UI (dashboards y botones)', () => {
  it('se carga después de los estilos de módulos', () => {
    expect(main.indexOf("titan-glass-ui.css")).toBeGreaterThan(main.indexOf('titan-modules-d.css'))
  })

  it('ninguna regla aplica al módulo Ponches', () => {
    const visual = rules().filter(rule => !/^(from|to)$/.test(rule.selector))

    expect(visual.length).toBeGreaterThan(10)

    for (const rule of visual) {
      expect(rule.selector).toContain(':root:not([data-workspace="ponches"])')
    }
  })

  it('cubre las métricas de cada módulo y los botones principales', () => {
    for (const cls of [
      '.dashboard-kpi-card',
      '.inventory-kpi-card',
      '.hd-kpi__panel',
      '.hdc-card',
      '.titan-kpi-card',
      '.titan-btn--primary',
      '.helpdesk-ui-button--primary',
      '.inventory-btn--primary',
      '.admin-button--primary',
    ]) {
      expect(css).toContain(cls)
    }
  })

  it('usa el color del módulo y no cambia tamaños', () => {
    expect(css).toContain('var(--workspace-primary')

    // Las decoraciones nuevas (::before/::after) sí tienen medidas propias.
    for (const rule of rules().filter(rule => !rule.selector.includes('::'))) {
      expect(rule.body).not.toMatch(/(^|[;\s])(width|height|padding|margin|display|grid-template)\s*:/)
    }
  })

  it('respeta movimiento reducido', () => {
    expect(css).toMatch(/@media \(prefers-reduced-motion: reduce\)/)
  })
})
