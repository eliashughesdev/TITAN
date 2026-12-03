import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

import { describe, expect, it } from 'vitest'

import { buildCsp, buildCspHeader, CSP_DIRECTIVES, injectCspMeta, isCspEnabled } from './csp.config'

const indexHtml = readFileSync(resolve(__dirname, 'index.html'), 'utf8')
const webConfig = readFileSync(resolve(__dirname, 'public/web.config'), 'utf8')

describe('Content-Security-Policy', () => {
  it('solo permite scripts propios y el cargador de Google Play (sin inline ni eval)', () => {
    const scripts = CSP_DIRECTIVES['script-src']

    expect(scripts).toContain("'self'")
    expect(scripts).not.toContain("'unsafe-inline'")
    expect(scripts).not.toContain("'unsafe-eval'")
    expect(scripts.every(source => source === "'self'" || source.startsWith('https://'))).toBe(true)
  })

  it('bloquea plugins y la inyección de <base>', () => {
    const policy = buildCsp()

    expect(policy).toContain("object-src 'none'")
    expect(policy).toContain("base-uri 'self'")
  })

  it('mantiene los orígenes que usan los módulos actuales', () => {
    const policy = buildCsp()

    // Mapas (OpenStreetMap), iconos de Google Play y PDF/Excel generados (blob:)
    expect(policy).toMatch(/img-src [^;]*https:/)
    expect(policy).toMatch(/img-src [^;]*blob:/)
    // Managed Google Play
    expect(policy).toMatch(/frame-src [^;]*https:\/\/play\.google\.com/)
    expect(policy).toMatch(/script-src [^;]*https:\/\/apis\.google\.com/)
    // SignalR
    expect(policy).toMatch(/connect-src [^;]*wss:/)
    // Inicio de sesión con Entra ID
    expect(policy).toMatch(/form-action [^;]*https:\/\/login\.microsoftonline\.com/)
  })

  it('frame-ancestors va solo en la cabecera (un <meta> lo ignora)', () => {
    expect(buildCsp()).not.toContain('frame-ancestors')
    expect(buildCspHeader()).toContain("frame-ancestors 'self'")
  })

  it('el web.config de IIS envía exactamente la misma política', () => {
    expect(webConfig).toContain(`name="Content-Security-Policy" value="${buildCspHeader()}"`)
  })

  it('index.html fuente no lleva CSP (el servidor de desarrollo usa scripts inline)', () => {
    expect(indexHtml).not.toContain('Content-Security-Policy')
  })

  it('inyecta el <meta> justo después del charset y antes de cualquier script', () => {
    const html = injectCspMeta(indexHtml)

    const meta = html.indexOf('http-equiv="Content-Security-Policy"')
    expect(meta).toBeGreaterThan(html.indexOf('<meta charset="UTF-8" />'))
    expect(meta).toBeLessThan(html.indexOf('<script'))
  })

  it('no duplica el <meta> si ya existe', () => {
    const once = injectCspMeta(indexHtml)

    expect(injectCspMeta(once)).toBe(once)
  })

  it('se puede desactivar con TITAN_CSP=off sin tocar código', () => {
    expect(isCspEnabled({})).toBe(true)
    expect(isCspEnabled({ TITAN_CSP: 'on' })).toBe(true)
    expect(isCspEnabled({ TITAN_CSP: 'OFF' })).toBe(false)
  })
})
