import { beforeEach, describe, expect, it, vi } from 'vitest'

vi.mock('../../../api/apiClient', () => ({
  default: { get: vi.fn() },
}))

import apiClient from '../../../api/apiClient'
import { downloadActionOf, downloadFiorellaFile } from './fiorellaDownload'

describe('exportaciones de Fiorella', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('reconoce la acción de descarga del servicio de Ponches', () => {
    expect(
      downloadActionOf({
        type: 'download',
        url: '/api/v1/fiorella/files/ponches_juan_20261203_101500.xlsx',
        filename: 'ponches_juan_20261203_101500.xlsx',
      }),
    ).toEqual({ filename: 'ponches_juan_20261203_101500.xlsx' })
  })

  it('toma el nombre de la URL si falta filename', () => {
    expect(
      downloadActionOf({ type: 'download', url: '/api/v1/fiorella/files/a_b.xlsx' }),
    ).toEqual({ filename: 'a_b.xlsx' })
  })

  it.each([
    null,
    'texto',
    { type: 'navigate', url: '/x' },
    { type: 'download', filename: '../secreto.xlsx' },
    { type: 'download', filename: 'reporte.exe' },
    { type: 'download', url: '/api/v1/fiorella/files/a%2F..%2Fb.xlsx' },
  ])('ignora acciones que no son descargas seguras: %o', action => {
    expect(downloadActionOf(action)).toBeNull()
  })

  it('descarga por el API de TitanMDM (con sesión), no por el servicio interno', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({ data: new Blob(['x']) } as never)

    const createObjectURL = vi.fn(() => 'blob:fiorella')
    const revokeObjectURL = vi.fn()
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: createObjectURL })
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: revokeObjectURL })
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined)

    await downloadFiorellaFile('ponches_todos_20261203.xlsx')

    expect(apiClient.get).toHaveBeenCalledWith(
      '/ponches/fiorella/files/ponches_todos_20261203.xlsx',
      { responseType: 'blob' },
    )
    expect(createObjectURL).toHaveBeenCalledTimes(1)
    expect(click).toHaveBeenCalledTimes(1)
    click.mockRestore()
  })
})
