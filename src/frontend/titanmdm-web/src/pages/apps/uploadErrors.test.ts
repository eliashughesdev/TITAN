import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

import { uploadErrorMessage, uploadProgressLabel } from './uploadErrors'

const axiosError = (status?: number, data?: unknown) => ({
  isAxiosError: true,
  response: status ? { status, data } : undefined,
})

describe('subida de paquetes grandes', () => {
  it('muestra el motivo real que devuelve el servidor', () => {
    expect(uploadErrorMessage(axiosError(400, { message: 'El APK no está firmado.' }))).toBe(
      'No fue posible cargar el paquete: El APK no está firmado.',
    )
  })

  it('explica el límite de tamaño del servidor web (413 y 404.13 de IIS)', () => {
    expect(uploadErrorMessage(axiosError(413))).toMatch(/tamaño máximo/)
    expect(uploadErrorMessage(axiosError(404, '<h3>HTTP Error 404.13 - Not Found</h3>'))).toMatch(/tamaño máximo/)
  })

  it('muestra la validación de ASP.NET y explica la subida cortada', () => {
    expect(
      uploadErrorMessage(
        axiosError(400, {
          title: 'One or more validation errors occurred.',
          errors: { '': ['Failed to read the request form. Unexpected end of request content.'] },
        }),
      ),
    ).toMatch(/La subida se interrumpió/)

    expect(
      uploadErrorMessage(axiosError(400, { errors: { version: ['The version field is required.'] } })),
    ).toBe('No fue posible cargar el paquete: The version field is required.')
  })

  it('distingue sesión, permisos, servidor y red', () => {
    expect(uploadErrorMessage(axiosError(401))).toMatch(/sesión/)
    expect(uploadErrorMessage(axiosError(403))).toMatch(/rol/)
    expect(uploadErrorMessage(axiosError(500))).toMatch(/HTTP 500/)
    expect(uploadErrorMessage(axiosError())).toMatch(/conexión/)
    expect(uploadErrorMessage(new Error('x'))).toBe('No fue posible cargar el paquete.')
  })

  it('progreso con porcentaje y MB', () => {
    expect(uploadProgressLabel(40 * 1024 * 1024, 80 * 1024 * 1024)).toBe('Subiendo… 50% (40.0 de 80.0 MB)')
    expect(uploadProgressLabel(80 * 1024 * 1024, 80 * 1024 * 1024)).toBe('Procesando paquete…')
    expect(uploadProgressLabel(5 * 1024 * 1024)).toBe('Subiendo… 5.0 MB')
  })

  it('IIS acepta APK grandes (≥ 512 MB) en el sitio de la consola y en la plantilla HTTPS', () => {
    const root = resolve(__dirname, '../../../../../..')
    const limits = [
      readFileSync(resolve(__dirname, '../../../public/web.config'), 'utf8'),
      readFileSync(resolve(root, 'deploy/Setup-TitanMDM-Https.ps1'), 'utf8'),
    ].map(text => [...text.matchAll(/maxAllowedContentLength="(\d+)"/g)].map(match => Number(match[1])))

    for (const values of limits) {
      expect(values.length).toBeGreaterThan(0)
      for (const value of values) expect(value).toBeGreaterThanOrEqual(512 * 1024 * 1024)
    }
  })
})
