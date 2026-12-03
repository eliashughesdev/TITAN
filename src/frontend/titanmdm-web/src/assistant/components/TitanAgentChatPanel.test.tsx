import {
  beforeEach,
  describe,
  expect,
  it,
  vi,
} from 'vitest'
import {
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react'

import type {
  TitanCapabilities,
  TitanTurnResponse,
} from '../api/titanAssistantApi'

const contextMocks = vi.hoisted(() => ({
  setAnimation: vi.fn(),
  clearMessage: vi.fn(),
  page: {
    pathname: '/devices',
    module: 'devices',
  },
}))

vi.mock('../context/TitanAssistantContext', () => ({
  useTitanAssistant: () => ({
    user: {
      id: 'user-1',
      organizationId: 'org-1',
      firstName: 'Cesar',
      lastName: 'Iglesias',
      fullName: 'Cesar Iglesias',
      email: 'cesar@example.com',
      roles: ['Operator'],
      permissions: ['devices.inventory.view'],
    },
    page: contextMocks.page,
    preferences: {
      reducedMotion: false,
    },
    setAnimation: contextMocks.setAnimation,
    clearMessage: contextMocks.clearMessage,
  }),
}))

vi.mock('../api/titanAssistantApi', async (
  importOriginal,
) => {
  const actual =
    await importOriginal<
      typeof import('../api/titanAssistantApi')
    >()

  return {
    ...actual,
    titanAssistantApi: {
      getCapabilities: vi.fn(),
      sendMessage: vi.fn(),
      listConversations: vi.fn(),
      getConversation: vi.fn(),
      deleteConversation: vi.fn(),
      confirmAction: vi.fn(),
      cancelAction: vi.fn(),
      downloadFile: vi.fn(),
    },
  }
})

import { titanAssistantApi } from '../api/titanAssistantApi'
import { TitanAgentChatPanel } from './TitanAgentChatPanel'

const onlineCapabilities: TitanCapabilities = {
  enabled: true,
  available: true,
  provider: 'OpenRouter',
  model: 'openrouter/free',
  tools: [
    {
      name: 'devices.list',
      title: 'Listar dispositivos',
      description: 'Inventario de dispositivos',
      kind: 0,
      requiredPermissions: ['devices.inventory.view'],
    },
  ],
}

const successfulTurn: TitanTurnResponse = {
  conversationId: 'conv-1',
  answer: 'Hay 3 dispositivos registrados.',
  provider: 'OpenRouter',
  model: 'openrouter/free',
  toolInvocations: [
    {
      tool: 'devices.list',
      kind: 'Read',
      startedAtUtc: '2026-01-01T00:00:00Z',
      durationMs: 14,
      success: true,
    },
  ],
  availableTools: ['devices.list'],
  cancelled: false,
}

function axiosError(
  overrides: Record<string, unknown>,
) {
  return {
    isAxiosError: true,
    ...overrides,
  }
}

function renderPanel() {
  const onClose = vi.fn()

  return {
    onClose,
    ...render(
      <TitanAgentChatPanel onClose={onClose} />,
    ),
  }
}

describe('TitanAgentChatPanel', () => {
  beforeEach(() => {
    vi.clearAllMocks()

    contextMocks.page = {
      pathname: '/devices',
      module: 'devices',
    }

    Element.prototype.scrollIntoView =
      vi.fn() as unknown as typeof Element.prototype.scrollIntoView
  })

  it('reports the active provider and authorized tools', async () => {
    vi.mocked(
      titanAssistantApi.getCapabilities,
    ).mockResolvedValue(onlineCapabilities)

    renderPanel()

    expect(
      await screen.findByText(/OpenRouter ·/),
    ).toBeInTheDocument()

    expect(
      screen.getByText(/Aquí puedo:\s+listar dispositivos/),
    ).toBeInTheDocument()

    // Sin la barra de opciones debajo del chat.
    expect(
      document.querySelector('.titan-agent-chat__tools'),
    ).toBeNull()

    expect(titanAssistantApi.getCapabilities).toHaveBeenCalledTimes(
      1,
    )
  })

  it('blocks the conversation when the account is not enabled', async () => {
    vi.mocked(
      titanAssistantApi.getCapabilities,
    ).mockRejectedValue(
      axiosError({ response: { status: 403 } }),
    )

    const { container } = renderPanel()

    expect(
      await screen.findByText(
        /no tiene habilitado el asistente/i,
      ),
    ).toBeInTheDocument()

    expect(
      (container.ownerDocument ?? document).querySelector(
        '.titan-agent-chat__status--forbidden',
      ),
    ).not.toBeNull()
  })

  it('surfaces network failures without inventing a tool answer', async () => {
    vi.mocked(
      titanAssistantApi.getCapabilities,
    ).mockResolvedValue(onlineCapabilities)

    vi.mocked(
      titanAssistantApi.sendMessage,
    ).mockRejectedValue(
      axiosError({ response: undefined }),
    )

    renderPanel()

    await screen.findByText(/OpenRouter ·/)

    fireEvent.change(
      screen.getByLabelText('Mensaje para Titan'),
      { target: { value: 'cuantos dispositivos' } },
    )

    fireEvent.click(
      screen.getByRole('button', {
        name: 'Enviar mensaje',
      }),
    )

    const failures = await screen.findAllByText(
      /No hay conexión con el servicio del asistente/i,
    )

    expect(failures.length).toBeGreaterThanOrEqual(1)

    expect(
      titanAssistantApi.sendMessage,
    ).toHaveBeenCalledWith(
      {
        conversationId: null,
        message: 'cuantos dispositivos',
        module: 'devices',
        workspace: null,
        route: '/devices',
      },
      expect.any(AbortSignal),
    )
  })

  it('renders the assistant answer with tool provenance', async () => {
    vi.mocked(
      titanAssistantApi.getCapabilities,
    ).mockResolvedValue(onlineCapabilities)

    vi.mocked(
      titanAssistantApi.sendMessage,
    ).mockResolvedValue(successfulTurn)

    renderPanel()

    await screen.findByText(/OpenRouter ·/)

    fireEvent.change(
      screen.getByLabelText('Mensaje para Titan'),
      { target: { value: 'cuantos dispositivos hay' } },
    )

    fireEvent.click(
      screen.getByRole('button', {
        name: 'Enviar mensaje',
      }),
    )

    expect(
      await screen.findByText(
        'Hay 3 dispositivos registrados.',
      ),
    ).toBeInTheDocument()

    await waitFor(() => {
      expect(
        screen.getByText(/devices\.list · 14 ms · OK/),
      ).toBeInTheDocument()
    })
  })

  it('cancels an in-flight consultation through the abort signal', async () => {
    vi.mocked(
      titanAssistantApi.getCapabilities,
    ).mockResolvedValue(onlineCapabilities)

    vi.mocked(
      titanAssistantApi.sendMessage,
    ).mockImplementation(
      (_request, signal) =>
        new Promise((_resolve, reject) => {
          signal?.addEventListener('abort', () => {
            reject(
              axiosError({ code: 'ERR_CANCELED' }),
            )
          })
        }),
    )

    renderPanel()

    await screen.findByText(/OpenRouter ·/)

    fireEvent.change(
      screen.getByLabelText('Mensaje para Titan'),
      { target: { value: 'consulta en curso' } },
    )

    fireEvent.click(
      screen.getByRole('button', {
        name: 'Enviar mensaje',
      }),
    )

    fireEvent.click(
      await screen.findByRole('button', {
        name: 'Cancelar consulta',
      }),
    )

    expect(
      await screen.findByText('Consulta cancelada.'),
    ).toBeInTheDocument()
  })

  describe('Titan por módulo', () => {
    const inventoryCapabilities: TitanCapabilities = {
      ...onlineCapabilities,
      tools: [
        {
          name: 'helpdesk.overview',
          title: 'Resumen de mesa de ayuda',
          description: 'Tickets',
          kind: 0,
          requiredPermissions: [],
          modules: ['helpdesk', 'dashboard'],
        },
        {
          name: 'devices.list',
          title: 'Listar dispositivos',
          description: 'Equipos',
          kind: 0,
          requiredPermissions: [],
          modules: ['devices'],
        },
      ],
      module: {
        key: 'inventory',
        title: 'Inventario',
        purpose: 'Inventario de activos.',
        available: true,
        guide: [],
        suggestions: ['¿Qué puedo hacer en inventario?'],
      },
      unauthorizedTools: [],
    }

    it('pide las capacidades del módulo actual y lo nombra', async () => {
      contextMocks.page = {
        pathname: '/inventory',
        module: 'inventory',
      }

      vi.mocked(
        titanAssistantApi.getCapabilities,
      ).mockResolvedValue(inventoryCapabilities)

      renderPanel()

      expect(
        await screen.findByText('Inventario', {
          selector: 'strong',
        }),
      ).toBeInTheDocument()

      expect(
        titanAssistantApi.getCapabilities,
      ).toHaveBeenCalledWith({
        module: 'inventory',
        workspace: null,
        route: '/inventory',
      })

      // En inventario no aparecen consultas de mesa de ayuda.
      expect(
        screen.queryByText('Resumen de mesa de ayuda'),
      ).not.toBeInTheDocument()
      expect(
        screen.queryByText('Listar dispositivos'),
      ).not.toBeInTheDocument()
      expect(
        screen.getByText(/orientarte sobre cómo usar la pantalla/),
      ).toBeInTheDocument()
    })

    it('muestra lo que el rol no permite y las sugerencias del módulo', async () => {
      vi.mocked(
        titanAssistantApi.getCapabilities,
      ).mockResolvedValue({
        ...onlineCapabilities,
        tools: [
          {
            name: 'devices.list',
            title: 'Listar dispositivos',
            description: 'Equipos',
            kind: 0,
            requiredPermissions: [],
            modules: ['devices'],
          },
        ],
        unauthorizedTools: [
          {
            name: 'devices.send_command',
            title: 'Enviar comando seguro a un equipo',
            description: 'Comandos',
            kind: 1,
            requiredPermissions: ['devices.commands.edit'],
            modules: ['devices'],
          },
        ],
        module: {
          key: 'devices',
          title: 'Dispositivos',
          purpose: 'Listado de equipos.',
          available: true,
          guide: [],
          suggestions: ['¿Qué equipos están desconectados?'],
        },
      })

      vi.mocked(
        titanAssistantApi.sendMessage,
      ).mockResolvedValue(successfulTurn)

      renderPanel()

      expect(
        await screen.findByText(/Tu rol no\s+permite/),
      ).toHaveTextContent('enviar comando seguro a un equipo')

      fireEvent.click(
        screen.getByRole('button', {
          name: '¿Qué equipos están desconectados?',
        }),
      )

      await waitFor(() => {
        expect(
          titanAssistantApi.sendMessage,
        ).toHaveBeenCalledWith(
          expect.objectContaining({
            message: '¿Qué equipos están desconectados?',
            module: 'devices',
          }),
          expect.any(AbortSignal),
        )
      })
    })

    it('no ofrece conversación en un módulo que Titan no atiende', async () => {
      vi.mocked(
        titanAssistantApi.getCapabilities,
      ).mockResolvedValue({
        ...onlineCapabilities,
        module: {
          key: 'ponches',
          title: 'Ponches',
          purpose: 'Atiende Fiorella.',
          available: false,
          guide: [],
          suggestions: [],
        },
      })

      renderPanel()

      expect(
        await screen.findByText('Titan no atiende este módulo.'),
      ).toBeInTheDocument()
      expect(
        screen.getByLabelText('Mensaje para Titan'),
      ).toBeDisabled()
    })
  })

  describe('acciones con confirmación', () => {
    const pendingTurn: TitanTurnResponse = {
      ...successfulTurn,
      answer: 'Necesito tu confirmación para Comprobar conexión (ping) en CK65.',
      toolInvocations: [],
      pendingAction: {
        id: 'act-1',
        tool: 'devices.send_command',
        title: 'Enviar comando seguro a un equipo',
        summary: 'Comprobar conexión (ping) en CK65 (serie S1, Android)',
        expiresAtUtc: '2026-12-03T12:05:00Z',
      },
    }

    async function askForAction() {
      vi.mocked(
        titanAssistantApi.getCapabilities,
      ).mockResolvedValue(onlineCapabilities)
      vi.mocked(
        titanAssistantApi.sendMessage,
      ).mockResolvedValue(pendingTurn)

      renderPanel()
      await screen.findByText(/OpenRouter ·/)

      fireEvent.change(
        screen.getByLabelText('Mensaje para Titan'),
        { target: { value: 'haz ping a la CK65' } },
      )
      fireEvent.click(
        screen.getByRole('button', { name: 'Enviar mensaje' }),
      )

      return screen.findByRole('group', {
        name: /Acción propuesta/,
      })
    }

    it('no ejecuta nada hasta que el usuario confirma', async () => {
      vi.mocked(
        titanAssistantApi.confirmAction,
      ).mockResolvedValue({
        success: true,
        message: 'Listo: comando enviado a CK65.',
        invocation: {
          tool: 'devices.send_command',
          kind: 'Action',
          startedAtUtc: '2026-12-03T12:00:00Z',
          durationMs: 9,
          success: true,
        },
      })

      const card = await askForAction()

      expect(card).toHaveTextContent('serie S1')
      expect(titanAssistantApi.confirmAction).not.toHaveBeenCalled()

      fireEvent.click(
        screen.getByRole('button', { name: /Confirmar/ }),
      )

      expect(
        await screen.findByText('Listo: comando enviado a CK65.'),
      ).toBeInTheDocument()

      expect(
        titanAssistantApi.confirmAction,
      ).toHaveBeenCalledWith('act-1', {
        module: 'devices',
        workspace: null,
        route: '/devices',
      })
      expect(screen.getByText('Ejecutada')).toBeInTheDocument()
      expect(
        screen.queryByRole('button', { name: /Confirmar/ }),
      ).not.toBeInTheDocument()
    })

    it('cancelar descarta la acción sin ejecutarla', async () => {
      vi.mocked(
        titanAssistantApi.cancelAction,
      ).mockResolvedValue({
        success: true,
        message: 'Acción cancelada.',
        errorCode: 'cancelled',
      })

      await askForAction()

      fireEvent.click(
        screen.getByRole('button', { name: /Cancelar$/ }),
      )

      expect(
        await screen.findByText('Descartada'),
      ).toBeInTheDocument()
      expect(titanAssistantApi.confirmAction).not.toHaveBeenCalled()
      expect(titanAssistantApi.cancelAction).toHaveBeenCalledWith(
        'act-1',
        expect.objectContaining({ module: 'devices' }),
      )
    })

    it('si la acción ya venció lo informa como fallida', async () => {
      vi.mocked(
        titanAssistantApi.confirmAction,
      ).mockRejectedValue(
        axiosError({
          response: {
            status: 404,
            data: { message: 'La acción ya no está disponible.' },
          },
        }),
      )

      await askForAction()

      fireEvent.click(
        screen.getByRole('button', { name: /Confirmar/ }),
      )

      expect(
        await screen.findByText('No se ejecutó'),
      ).toBeInTheDocument()
      expect(
        screen.getByText('La acción ya no está disponible.'),
      ).toBeInTheDocument()
    })
  })

  describe('descargas de Titan', () => {
    it('muestra el botón Descargar y baja el archivo al pulsarlo', async () => {
      vi.mocked(
        titanAssistantApi.getCapabilities,
      ).mockResolvedValue(onlineCapabilities)
      vi.mocked(
        titanAssistantApi.sendMessage,
      ).mockResolvedValue({
        ...successfulTurn,
        answer: 'Listo, usa el botón Descargar.',
        toolInvocations: [],
        downloads: [
          {
            title: 'Excel de entregas (pendientes de devolución, 2 registros)',
            url: '/itam/exports/deliveries?period=pending',
            fileName: 'entregas.xlsx',
          },
        ],
      })
      vi.mocked(
        titanAssistantApi.downloadFile,
      ).mockResolvedValue(undefined)

      renderPanel()
      await screen.findByText(/OpenRouter ·/)

      fireEvent.change(
        screen.getByLabelText('Mensaje para Titan'),
        { target: { value: 'exporta las entregas pendientes' } },
      )
      fireEvent.click(
        screen.getByRole('button', { name: 'Enviar mensaje' }),
      )

      const button = await screen.findByRole('button', {
        name: /Descargar Excel de entregas/,
      })

      fireEvent.click(button)

      await waitFor(() => {
        expect(
          titanAssistantApi.downloadFile,
        ).toHaveBeenCalledWith({
          title: 'Excel de entregas (pendientes de devolución, 2 registros)',
          url: '/itam/exports/deliveries?period=pending',
          fileName: 'entregas.xlsx',
        })
      })

      expect(
        await screen.findByText(/Descargado ·/),
      ).toBeInTheDocument()
    })
  })
})
