import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

// Los iconos se publican con nombre versionado: una PWA instalada solo
// actualiza su icono cuando cambia la URL en el manifiesto.
const root = resolve(__dirname, '../..')
const read = (file: string) => readFileSync(resolve(root, file), 'utf8')

function iconUrls(text: string): string[] {
  return [...text.matchAll(/\/icons\/[\w-]+\.png/g)].map(match => match[0])
}

describe('logo de la PWA', () => {
  const manifest = JSON.parse(read('public/manifest.webmanifest')) as {
    icons: { src: string }[]
    shortcuts: { icons: { src: string }[] }[]
  }

  it('el manifiesto usa los iconos nuevos (v2) y existen', () => {
    const urls = [
      ...manifest.icons.map(icon => icon.src),
      ...manifest.shortcuts.flatMap(shortcut => shortcut.icons.map(icon => icon.src)),
    ]

    expect(urls.length).toBeGreaterThan(0)

    for (const url of urls) {
      expect(url).toMatch(/-v2\.png$/)
      expect(existsSync(resolve(root, 'public', url.slice(1)))).toBe(true)
    }
  })

  it('index.html y el service worker apuntan a los iconos nuevos', () => {
    const urls = [...iconUrls(read('index.html')), ...iconUrls(read('public/sw.js'))]

    expect(urls.length).toBeGreaterThan(0)
    expect(urls.every(url => url.endsWith('-v2.png'))).toBe(true)
  })

  it('el service worker cambió de versión para limpiar la caché anterior', () => {
    expect(read('public/sw.js')).toContain("const VERSION = 'titanmdm-v3'")
  })

  it('los iconos v2 son el logo nuevo (mismos bytes que el original actualizado)', () => {
    for (const name of ['icon-192', 'icon-512', 'icon-maskable-192', 'icon-maskable-512', 'apple-touch-icon', 'favicon-32']) {
      const current = readFileSync(resolve(root, `public/icons/${name}.png`))
      const versioned = readFileSync(resolve(root, `public/icons/${name}-v2.png`))
      expect(versioned.equals(current)).toBe(true)
    }
  })
})
