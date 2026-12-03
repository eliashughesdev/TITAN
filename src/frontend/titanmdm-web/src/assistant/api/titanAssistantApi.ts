import { isAxiosError } from 'axios'

import apiClient from '../../api/apiClient'

export type TitanToolKind =
  | 'read'
  | 'action'
  | 'sensitive'

export interface TitanToolDescriptor {
  name: string
  title: string
  description: string
  kind: number | string
  requiredPermissions: string[]
  /** Módulos donde aplica; vacío o ausente = general. */
  modules?: string[] | null
}

/** Módulo actual tal como lo conoce Titan (backend). */
export interface TitanModuleInfo {
  key: string
  title: string
  purpose: string
  available: boolean
  guide: string[]
  suggestions: string[]
  workspace?: string | null
  workspaceTitle?: string | null
}

export interface TitanCapabilities {
  enabled: boolean
  available: boolean
  provider: string
  model: string
  tools: TitanToolDescriptor[]
  module?: TitanModuleInfo | null
  /** Lo que el rol del usuario no puede usar. */
  unauthorizedTools?: TitanToolDescriptor[]
}

/** Acción propuesta por Titan que espera confirmación. */
export interface TitanPendingAction {
  id: string
  tool: string
  title: string
  summary: string
  expiresAtUtc: string
}

export interface TitanActionOutcome {
  success: boolean
  message: string
  errorCode?: string | null
  invocation?: TitanToolInvocation | null
}

export interface TitanContextRequest {
  module?: string | null
  workspace?: string | null
  route?: string | null
}

export interface TitanProviderStatus {
  name: string
  enabled: boolean
  available: boolean
  model: string
  detail?: string | null
  checkedAtUtc?: string | null
  latencyMs?: number | null
}

export interface TitanProviderConfiguration {
  preferredProvider: string
  requestTimeoutSeconds: number
  maxTokens: number
  maxTurnsPerWindow: number
  quotaWindowSeconds: number
  providers: TitanProviderStatus[]
}

export interface TitanToolInvocation {
  tool: string
  kind: string
  startedAtUtc: string
  durationMs: number
  success: boolean
  errorCode?: string | null
}

export interface TitanTurnResponse {
  conversationId: string
  answer: string
  provider: string
  model: string
  toolInvocations: TitanToolInvocation[]
  availableTools: string[]
  cancelled: boolean
  pendingAction?: TitanPendingAction | null
  /** Archivos generados en el turno (p. ej. Excel de Inventario). */
  downloads?: TitanDownload[] | null
}

export interface TitanDownload {
  title: string
  url: string
  fileName: string
}

export interface TitanConversationSummary {
  id: string
  title: string
  createdAtUtc: string
  updatedAtUtc: string
  messageCount: number
}

export interface TitanConversationEntry {
  id: string
  role: string
  content: string
  createdAtUtc: string
  toolInvocations: TitanToolInvocation[]
}

export interface TitanConversation {
  id: string
  title: string
  createdAtUtc: string
  updatedAtUtc: string
  entries: TitanConversationEntry[]
}

export interface TitanTurnRequest {
  conversationId?: string | null
  message: string
  /** Pantalla funcional (dashboard, devices, policies...). */
  module?: string | null
  /** Espacio de trabajo activo (windows, android, inventory, helpdesk...). */
  workspace?: string | null
  /** Ruta actual, para ayuda contextual. */
  route?: string | null
}

export function toolKindOf(
  kind: number | string | undefined,
): TitanToolKind {
  if (kind === 1 || kind === 'Action') {
    return 'action'
  }

  if (kind === 2 || kind === 'Sensitive') {
    return 'sensitive'
  }

  return 'read'
}

/** Verdadero si la herramienta aplica al módulo (o es general). */
export function toolAppliesTo(
  tool: TitanToolDescriptor,
  module: string | null | undefined,
): boolean {
  const modules = tool.modules ?? []

  if (modules.length === 0) {
    return true
  }

  return (
    !!module &&
    modules.some(
      (item) =>
        item.toLowerCase() === module.toLowerCase(),
    )
  )
}

/** Herramientas propias del módulo (sin las generales). */
export function moduleToolsOf(
  tools: TitanToolDescriptor[],
  module: string | null | undefined,
): TitanToolDescriptor[] {
  return tools.filter(
    (tool) =>
      (tool.modules ?? []).length > 0 &&
      toolAppliesTo(tool, module),
  )
}

/**
 * Cliente tipado de la superficie real del asistente
 * empresarial (`/api/titan-assistant`). El backend es la
 * única autoridad sobre permisos, alcance, herramientas y
 * proveedor activo; el frontend nunca decide esas reglas.
 */
export const titanAssistantApi = {
  async getProviderConfiguration(
    signal?: AbortSignal,
  ): Promise<TitanProviderConfiguration> {
    const { data } =
      await apiClient.get<TitanProviderConfiguration>(
        '/titan-assistant/providers',
        signal ? { signal } : undefined,
      )

    return {
      ...data,
      providers: data.providers ?? [],
    }
  },

  async getCapabilities(
    context?: TitanContextRequest,
  ): Promise<TitanCapabilities> {
    const params: Record<string, string> = {}

    if (context?.module) params.module = context.module
    if (context?.workspace) params.workspace = context.workspace
    if (context?.route) params.route = context.route

    const { data } =
      Object.keys(params).length > 0
        ? await apiClient.get<TitanCapabilities>(
            '/titan-assistant/capabilities',
            { params },
          )
        : await apiClient.get<TitanCapabilities>(
            '/titan-assistant/capabilities',
          )

    return {
      ...data,
      provider: data.provider ?? 'none',
      model: data.model ?? '',
      tools: data.tools ?? [],
      module: data.module ?? null,
      unauthorizedTools: data.unauthorizedTools ?? [],
    }
  },

  /**
   * Descarga un archivo que preparó Titan. Solo rutas internas del API
   * (nunca URLs externas) y con la sesión del usuario.
   */
  async downloadFile(download: TitanDownload): Promise<void> {
    if (!/^\/[a-z0-9/_-]+(\?[\w=&%.-]*)?$/i.test(download.url)) {
      throw new Error('Ruta de descarga no permitida.')
    }

    const { data } = await apiClient.get<Blob>(download.url, {
      responseType: 'blob',
    })

    const href = URL.createObjectURL(data)

    try {
      const link = document.createElement('a')
      link.href = href
      link.download = download.fileName || 'titan.xlsx'
      link.rel = 'noopener'
      document.body.appendChild(link)
      link.click()
      link.remove()
    } finally {
      window.setTimeout(() => URL.revokeObjectURL(href), 1000)
    }
  },

  /** Ejecuta una acción propuesta (el backend revalida todo). */
  async confirmAction(
    actionId: string,
    context?: TitanContextRequest,
  ): Promise<TitanActionOutcome> {
    const { data } =
      await apiClient.post<TitanActionOutcome>(
        `/titan-assistant/actions/${actionId}/confirm`,
        context ?? {},
      )

    return data
  },

  async cancelAction(
    actionId: string,
    context?: TitanContextRequest,
  ): Promise<TitanActionOutcome> {
    const { data } =
      await apiClient.post<TitanActionOutcome>(
        `/titan-assistant/actions/${actionId}/cancel`,
        context ?? {},
      )

    return data
  },

  async sendMessage(
    request: TitanTurnRequest,
    signal?: AbortSignal,
  ): Promise<TitanTurnResponse> {
    const { data } =
      await apiClient.post<TitanTurnResponse>(
        '/titan-assistant/messages',
        request,
        signal ? { signal } : undefined,
      )

    return {
      ...data,
      toolInvocations:
        data.toolInvocations ?? [],
      availableTools:
        data.availableTools ?? [],
      cancelled: Boolean(data.cancelled),
      pendingAction: data.pendingAction ?? null,
      downloads: data.downloads ?? [],
    }
  },

  async listConversations(): Promise<
    TitanConversationSummary[]
  > {
    const { data } = await apiClient.get<{
      conversations: TitanConversationSummary[]
    }>('/titan-assistant/conversations')

    return data.conversations ?? []
  },

  async getConversation(
    conversationId: string,
  ): Promise<TitanConversation> {
    const { data } =
      await apiClient.get<TitanConversation>(
        `/titan-assistant/conversations/${conversationId}`,
      )

    return {
      ...data,
      entries: data.entries ?? [],
    }
  },

  async deleteConversation(
    conversationId: string,
  ): Promise<void> {
    await apiClient.delete(
      `/titan-assistant/conversations/${conversationId}`,
    )
  },
}

export type TitanFailureKind =
  | 'cancelled'
  | 'forbidden'
  | 'unauthorized'
  | 'unavailable'
  | 'timeout'
  | 'network'
  | 'validation'
  | 'unknown'

export interface TitanFailure {
  kind: TitanFailureKind
  message: string
}

function serverMessage(
  error: unknown,
): string | null {
  if (!isAxiosError(error)) {
    return null
  }

  const data = error.response?.data as
    | { message?: string; detail?: string }
    | undefined

  return (
    data?.message ??
    data?.detail ??
    null
  )
}

/**
 * Traduce fallos de transporte/permiso a un estado que la
 * interfaz pueda mostrar sin inventar información. Nunca
 * expone la respuesta cruda del proveedor.
 */
export function describeTitanFailure(
  error: unknown,
): TitanFailure {
  if (!isAxiosError(error)) {
    return {
      kind: 'unknown',
      message:
        'No se pudo completar la solicitud con Titan.',
    }
  }

  if (error.code === 'ERR_CANCELED') {
    return {
      kind: 'cancelled',
      message: 'Consulta cancelada.',
    }
  }

  const status = error.response?.status
  const detail = serverMessage(error)

  switch (status) {
    case 401:
      return {
        kind: 'unauthorized',
        message:
          'Tu sesión expiró. Inicia sesión nuevamente.',
      }

    case 403:
      return {
        kind: 'forbidden',
        message:
          detail ??
          'Tu cuenta no tiene habilitado el asistente o le falta el permiso requerido.',
      }

    case 404:
      return {
        kind: 'validation',
        message:
          detail ??
          'La acción ya no está disponible.',
      }

    case 400:
      return {
        kind: 'validation',
        message:
          detail ??
          'La consulta no es válida para el asistente.',
      }

    case 503:
      return {
        kind: 'unavailable',
        message:
          detail ??
          'El asistente no está disponible en este momento.',
      }

    default:
      break
  }

  if (
    error.code === 'ECONNABORTED' ||
    error.code === 'ETIMEDOUT'
  ) {
    return {
      kind: 'timeout',
      message:
        'El asistente tardó demasiado en responder. Inténtalo de nuevo.',
    }
  }

  if (!error.response) {
    return {
      kind: 'network',
      message:
        'No hay conexión con el servicio del asistente.',
    }
  }

  return {
    kind: 'unknown',
    message:
      detail ??
      'El asistente no pudo completar la respuesta.',
  }
}
