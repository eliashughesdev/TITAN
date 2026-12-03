import {
  beforeEach,
  describe,
  expect,
  it,
  vi,
} from 'vitest'

import apiClient from '../../api/apiClient'
import {
  describeTitanFailure,
  moduleToolsOf,
  titanAssistantApi,
  toolAppliesTo,
  type TitanToolDescriptor,
} from './titanAssistantApi'

vi.mock('../../api/apiClient', () => ({
  default: {
    get: vi.fn(),
    post: vi.fn(),
    put: vi.fn(),
    delete: vi.fn(),
  },
}))

const tool = (
  name: string,
  modules?: string[] | null,
): TitanToolDescriptor => ({
  name,
  title: name,
  description: name,
  kind: 0,
  requiredPermissions: [],
  modules,
})

describe('Titan por módulo', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('una herramienta sin módulos es general', () => {
    expect(toolAppliesTo(tool('a'), 'inventory')).toBe(true)
    expect(toolAppliesTo(tool('a', []), 'inventory')).toBe(true)
  })

  it('una herramienta de mesa de ayuda no aplica en inventario', () => {
    const helpdesk = tool('helpdesk.overview', ['helpdesk'])

    expect(toolAppliesTo(helpdesk, 'inventory')).toBe(false)
    expect(toolAppliesTo(helpdesk, 'HELPDESK')).toBe(true)
    expect(toolAppliesTo(helpdesk, null)).toBe(false)
  })

  it('moduleToolsOf excluye las generales', () => {
    const tools = [
      tool('general'),
      tool('devices.list', ['devices']),
      tool('helpdesk.overview', ['helpdesk']),
    ]

    expect(
      moduleToolsOf(tools, 'devices').map((item) => item.name),
    ).toEqual(['devices.list'])
  })

  it('pide las capacidades del módulo y del espacio de trabajo', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({
      data: {
        enabled: true,
        available: true,
        provider: 'OpenRouter',
        model: 'm',
        tools: [],
        module: {
          key: 'inventory',
          title: 'Inventario',
          purpose: 'p',
          available: true,
          guide: [],
          suggestions: [],
        },
      },
    } as never)

    const caps = await titanAssistantApi.getCapabilities({
      module: 'inventory',
      workspace: 'inventory',
    })

    expect(apiClient.get).toHaveBeenCalledWith(
      '/titan-assistant/capabilities',
      { params: { module: 'inventory', workspace: 'inventory' } },
    )
    expect(caps.module?.title).toBe('Inventario')
    expect(caps.unauthorizedTools).toEqual([])
  })

  it('confirma y cancela acciones con su contexto', async () => {
    vi.mocked(apiClient.post).mockResolvedValue({
      data: { success: true, message: 'Listo' },
    } as never)

    const context = {
      module: 'devices',
      workspace: 'android',
      route: '/devices',
    }

    await titanAssistantApi.confirmAction('a-1', context)
    await titanAssistantApi.cancelAction('a-2', context)

    expect(apiClient.post).toHaveBeenNthCalledWith(
      1,
      '/titan-assistant/actions/a-1/confirm',
      context,
    )
    expect(apiClient.post).toHaveBeenNthCalledWith(
      2,
      '/titan-assistant/actions/a-2/cancel',
      context,
    )
  })

  it('una acción vencida se informa sin inventar detalles', () => {
    const failure = describeTitanFailure({
      isAxiosError: true,
      response: {
        status: 404,
        data: { message: 'La acción ya no está disponible: venció.' },
      },
    })

    expect(failure.kind).toBe('validation')
    expect(failure.message).toContain('venció')
  })

  it('descarga archivos de Titan solo desde rutas internas del API', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({ data: new Blob(['x']) } as never)
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: vi.fn(() => 'blob:t') })
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: vi.fn() })
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined)

    await titanAssistantApi.downloadFile({
      title: 'Excel',
      url: '/itam/exports/returns?period=all&q=CK65%20A',
      fileName: 'devoluciones.xlsx',
    })

    expect(apiClient.get).toHaveBeenCalledWith(
      '/itam/exports/returns?period=all&q=CK65%20A',
      { responseType: 'blob' },
    )
    expect(click).toHaveBeenCalledTimes(1)

    for (const url of ['https://evil.example/x', '//evil.example/x', '/itam/../../x', 'javascript:alert(1)']) {
      await expect(
        titanAssistantApi.downloadFile({ title: 'x', url, fileName: 'x.xlsx' }),
      ).rejects.toThrow()
    }

    click.mockRestore()
  })
})
