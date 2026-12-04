import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

import { allowLargeUploads } from './largeUploads.config'

describe('subidas grandes por la consola', () => {
  it('quita el corte de 5 minutos de Node', () => {
    const server = { requestTimeout: 300_000 }

    allowLargeUploads(server)

    expect(server.requestTimeout).toBe(0)
  })

  it('tolera un servidor ausente (modo middleware)', () => {
    expect(() => allowLargeUploads(null)).not.toThrow()
  })

  it('el plugin está registrado en vite.config', () => {
    const config = readFileSync(resolve(__dirname, 'vite.config.ts'), 'utf8')

    expect(config).toContain('titanLargeUploads()')
    expect(config).toContain('configurePreviewServer')
  })
})
