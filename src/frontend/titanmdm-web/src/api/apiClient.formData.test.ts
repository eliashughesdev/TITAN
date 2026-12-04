import type { InternalAxiosRequestConfig } from 'axios'
import { describe, expect, it } from 'vitest'

import apiClient from './apiClient'

/**
 * ✅ Fix: el Content-Type JSON por defecto hacía que axios convirtiera el
 * FormData en JSON. El API recibía {"file":{}} en vez de multipart y
 * respondía "The file/name/version/packageType field is required" al
 * subir un APK (y lo mismo en adjuntos de Helpdesk).
 */
async function capture(data: unknown) {
  let seen: InternalAxiosRequestConfig | undefined

  await apiClient.post('/software-packages', data, {
    adapter: async config => {
      seen = config
      return { data: {}, status: 200, statusText: 'OK', headers: {}, config }
    },
  })

  return seen!
}

describe('apiClient con FormData', () => {
  it('envía el FormData tal cual (multipart), no como JSON', async () => {
    const form = new FormData()
    form.append('name', 'WMS')
    form.append('version', '4.3.0.0')
    form.append('packageType', 'APK')
    form.append('file', new Blob(['PK']), 'wms.apk')

    const config = await capture(form)

    expect(config.data).toBeInstanceOf(FormData)
    expect(String(config.headers.getContentType() ?? '')).not.toContain('application/json')
  })

  it('las peticiones JSON siguen igual', async () => {
    const config = await capture({ name: 'x' })

    expect(config.data).toBe('{"name":"x"}')
    expect(String(config.headers.getContentType())).toContain('application/json')
  })
})
