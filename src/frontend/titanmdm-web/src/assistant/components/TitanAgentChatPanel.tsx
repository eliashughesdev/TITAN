import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type FormEvent,
  type KeyboardEvent,
} from 'react'
import { createPortal } from 'react-dom'
import {
  AlertCircle,
  ArrowLeft,
  Bot,
  Check,
  Download,
  Lock,
  History,
  Plus,
  RefreshCw,
  Send,
  ShieldCheck,
  Sparkles,
  Square,
  Trash2,
  WifiOff,
  X,
} from 'lucide-react'

import {
  describeTitanFailure,
  titanAssistantApi,
  toolAppliesTo,
  toolKindOf,
  type TitanCapabilities,
  type TitanConversationSummary,
  type TitanDownload,
  type TitanPendingAction,
  type TitanToolInvocation,
} from '../api/titanAssistantApi'
import {
  useTitanAssistant,
  type TitanAnimationState,
} from '../context/TitanAssistantContext'
import { useOptionalWorkspace } from '../../workspace/WorkspaceContext'
import { titanRouteOf } from '../config/titanPageModule'
import '../styles/titan-agent-chat.css'

type Connection =
  | 'connecting'
  | 'online'
  | 'offline'
  | 'forbidden'

type PendingState =
  | 'waiting'
  | 'running'
  | 'done'
  | 'failed'
  | 'cancelled'

interface ChatLine {
  id: number
  role: 'user' | 'assistant'
  content: string
  invocations?: TitanToolInvocation[]
  cancelled?: boolean
  failed?: boolean
  /** Aviso del sistema (por ejemplo, cambio de módulo). */
  notice?: boolean
  pendingAction?: TitanPendingAction
  pendingState?: PendingState
  downloads?: TitanDownload[]
}

interface Props {
  onClose: () => void
}

function prettyModule(module: string): string {
  return module
    .replace(/-/g, ' ')
    .trim() || 'general'
}

function MessageLine({
  line,
  onResolve,
}: {
  line: ChatLine
  onResolve?: (
    line: ChatLine,
    confirm: boolean,
  ) => void
}) {
  const invocations =
    line.invocations ?? []

  const pending = line.pendingAction
  const busy = line.pendingState === 'running'
  const downloads = line.downloads ?? []

  return (
    <div
      className={
        'titan-agent-chat__message ' +
        `titan-agent-chat__message--${line.role}` +
        (line.failed
          ? ' titan-agent-chat__message--failed'
          : '')
      }
    >
      <div
        className={
          'titan-agent-chat__bubble' +
          (line.notice
            ? ' titan-agent-chat__bubble--notice'
            : '')
        }
      >
        {line.content}
      </div>

      {downloads.length > 0 && (
        <div className="titan-agent-chat__downloads">
          {downloads.map((download) => (
            <DownloadButton
              key={download.url}
              download={download}
            />
          ))}
        </div>
      )}

      {pending && (
        <div
          className="titan-agent-chat__action"
          role="group"
          aria-label={`Acción propuesta: ${pending.title}`}
        >
          <strong>{pending.title}</strong>
          <span>{pending.summary}</span>

          {(line.pendingState === 'waiting' ||
            busy) && (
            <div className="titan-agent-chat__action-buttons">
              <button
                type="button"
                className="titan-agent-chat__action-confirm"
                disabled={busy}
                onClick={() => onResolve?.(line, true)}
              >
                <Check size={13} />
                {busy ? 'Ejecutando…' : 'Confirmar'}
              </button>
              <button
                type="button"
                className="titan-agent-chat__action-cancel"
                disabled={busy}
                onClick={() => onResolve?.(line, false)}
              >
                <X size={13} />
                Cancelar
              </button>
            </div>
          )}

          {line.pendingState === 'done' && (
            <span className="titan-agent-chat__action-state">
              Ejecutada
            </span>
          )}
          {line.pendingState === 'cancelled' && (
            <span className="titan-agent-chat__action-state">
              Descartada
            </span>
          )}
          {line.pendingState === 'failed' && (
            <span className="titan-agent-chat__action-state titan-agent-chat__action-state--failed">
              No se ejecutó
            </span>
          )}
        </div>
      )}

      {invocations.length > 0 && (
        <div className="titan-agent-chat__invocations">
          {invocations.map((invocation, index) => (
            <span
              key={`${line.id}-${index}`}
              className={
                'titan-agent-chat__invocation' +
                (invocation.success
                  ? ''
                  : ' titan-agent-chat__invocation--failed')
              }
            >
              {invocation.tool} ·{' '}
              {invocation.durationMs} ms ·{' '}
              {invocation.success
                ? 'OK'
                : (invocation.errorCode ?? 'error')}
            </span>
          ))}
        </div>
      )}

      {line.cancelled && (
        <span className="titan-agent-chat__message-meta">
          Cancelada por el usuario
        </span>
      )}

      {!line.notice && (
        <span className="titan-agent-chat__message-meta">
          {line.role === 'user' ? 'Tú' : 'Titan'}
        </span>
      )}
    </div>
  )
}

function DownloadButton({
  download,
}: {
  download: TitanDownload
}) {
  const [state, setState] = useState<
    'idle' | 'working' | 'done' | 'failed'
  >('idle')

  const run = async () => {
    setState('working')

    try {
      await titanAssistantApi.downloadFile(download)
      setState('done')
    } catch {
      setState('failed')
    }
  }

  return (
    <button
      type="button"
      className={
        'titan-agent-chat__download' +
        (state === 'failed'
          ? ' titan-agent-chat__download--failed'
          : '')
      }
      disabled={state === 'working'}
      onClick={() => void run()}
      title={download.title}
    >
      <Download size={14} />
      {state === 'working'
        ? 'Descargando…'
        : state === 'failed'
          ? 'No se pudo descargar · reintentar'
          : state === 'done'
            ? `Descargado · ${download.title}`
            : `Descargar ${download.title}`}
    </button>
  )
}

export function TitanAgentChatPanel({
  onClose,
}: Props) {
  const {
    user,
    page,
    setAnimation,
    clearMessage,
  } = useTitanAssistant()

  // Contexto de cada mensaje: módulo, espacio de trabajo y pantalla.
  // Los permisos no viajan desde el navegador: el backend los toma del
  // token y solo ofrece al modelo las herramientas autorizadas.
  const activeWorkspaceId =
    useOptionalWorkspace()?.activeWorkspaceId ?? null

  const [capabilities, setCapabilities] =
    useState<TitanCapabilities | null>(null)
  const [connection, setConnection] =
    useState<Connection>('connecting')
  const [connectionError, setConnectionError] =
    useState('')
  const [lines, setLines] = useState<ChatLine[]>([])
  const [input, setInput] = useState('')
  const [sending, setSending] = useState(false)
  const [error, setError] = useState('')
  const [conversationId, setConversationId] =
    useState<string | null>(null)
  const [history, setHistory] = useState<
    TitanConversationSummary[]
  >([])
  const [loadingHistory, setLoadingHistory] =
    useState(false)
  const [screen, setScreen] =
    useState<'chat' | 'history'>('chat')

  const nextId = useRef(0)
  const mounted = useRef(true)
  const abortRef = useRef<AbortController | null>(null)
  const avatarTimer = useRef<number | null>(null)
  const endRef = useRef<HTMLDivElement | null>(null)
  const inputRef = useRef<HTMLTextAreaElement | null>(null)

  const firstName = user?.firstName ?? 'usuario'
  const moduleInfo = capabilities?.module ?? null
  const moduleName =
    moduleInfo?.title ?? prettyModule(page.module)
  const moduleKey = moduleInfo?.key ?? page.module
  const pageRoute = titanRouteOf(page)
  const previousModule = useRef<string | null>(null)

  const clearAvatarTimer = useCallback(() => {
    if (avatarTimer.current !== null) {
      window.clearTimeout(avatarTimer.current)
      avatarTimer.current = null
    }
  }, [])

  const setAvatar = useCallback(
    (
      state: TitanAnimationState,
      resetAfter?: number,
    ) => {
      clearAvatarTimer()
      setAnimation(state, 'user')

      if (resetAfter) {
        avatarTimer.current = window.setTimeout(() => {
          avatarTimer.current = null
          clearMessage()
        }, resetAfter)
      }
    },
    [clearAvatarTimer, setAnimation, clearMessage],
  )

  const loadCapabilities = useCallback(async () => {
    try {
      const caps =
        await titanAssistantApi.getCapabilities({
          module: page.module,
          workspace: activeWorkspaceId,
          route: pageRoute,
        })

      if (!mounted.current) return

      setCapabilities(caps)

      if (!caps.enabled || !caps.available) {
        setConnection('offline')
        setConnectionError(
          caps.enabled
            ? 'El proveedor de IA no está disponible.'
            : 'El asistente no está habilitado.',
        )
      } else {
        setConnection('online')
      }
    } catch (cause) {
      if (!mounted.current) return

      const failure = describeTitanFailure(cause)

      setConnection(
        failure.kind === 'forbidden'
          ? 'forbidden'
          : 'offline',
      )
      setConnectionError(failure.message)
    }
  }, [page.module, activeWorkspaceId, pageRoute])

  const retry = useCallback(() => {
    setConnection('connecting')
    setConnectionError('')
    void loadCapabilities()
  }, [loadCapabilities])

  useEffect(() => {
    mounted.current = true
    inputRef.current?.focus()

    return () => {
      mounted.current = false
      abortRef.current?.abort()
      clearAvatarTimer()
      clearMessage()
    }
  }, [clearAvatarTimer, clearMessage])

  // Cada vez que el usuario cambia de módulo, Titan vuelve a pedir
  // al backend qué es ese módulo y qué puede hacer ahí con su rol.
  useEffect(() => {
    void loadCapabilities()
  }, [loadCapabilities])

  useEffect(() => {
    endRef.current?.scrollIntoView({
      behavior: 'smooth',
      block: 'end',
    })
  }, [lines, sending, error, screen])

  const addLine = useCallback(
    (
      role: ChatLine['role'],
      content: string,
      extra?: Partial<
        Omit<ChatLine, 'id' | 'role' | 'content'>
      >,
    ) => {
      const id = ++nextId.current

      setLines((current) => [
        ...current,
        { id, role, content, ...extra },
      ])
    },
    [],
  )

  // Aviso visible cuando cambia el módulo con una conversación
  // abierta: deja claro dónde está Titan ahora.
  useEffect(() => {
    if (!moduleInfo) return

    const previous = previousModule.current
    previousModule.current = moduleInfo.key

    if (
      previous === null ||
      previous === moduleInfo.key ||
      lines.length === 0
    ) {
      return
    }

    addLine(
      'assistant',
      `Ahora estás en ${moduleInfo.title}. ${moduleInfo.purpose}`,
      { notice: true },
    )
    // Solo reacciona al cambio de módulo.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [moduleInfo?.key])

  const resolveAction = useCallback(
    async (line: ChatLine, confirm: boolean) => {
      const action = line.pendingAction
      if (!action) return

      const setState = (state: PendingState) =>
        setLines((current) =>
          current.map((item) =>
            item.id === line.id
              ? { ...item, pendingState: state }
              : item,
          ),
        )

      setState('running')
      setError('')

      const context = {
        module: page.module,
        workspace: activeWorkspaceId,
        route: pageRoute,
      }

      try {
        const outcome = confirm
          ? await titanAssistantApi.confirmAction(
              action.id,
              context,
            )
          : await titanAssistantApi.cancelAction(
              action.id,
              context,
            )

        if (!mounted.current) return

        setState(
          !confirm
            ? 'cancelled'
            : outcome.success
              ? 'done'
              : 'failed',
        )

        addLine('assistant', outcome.message, {
          failed: confirm && !outcome.success,
          invocations: outcome.invocation
            ? [outcome.invocation]
            : undefined,
        })

        setAvatar(
          confirm && outcome.success
            ? 'success'
            : confirm
              ? 'warning'
              : 'idle',
          2400,
        )
      } catch (cause) {
        if (!mounted.current) return

        const failure = describeTitanFailure(cause)
        setState('failed')
        addLine('assistant', failure.message, {
          failed: true,
        })
        setAvatar('error', 3000)
      }
    },
    [
      page.module,
      pageRoute,
      activeWorkspaceId,
      addLine,
      setAvatar,
    ],
  )

  const send = useCallback(
    async (event?: FormEvent<HTMLFormElement>, preset?: string) => {
      event?.preventDefault()

      const message = (preset ?? input).trim()

      if (message.length < 2 || sending) return

      setInput('')
      setError('')
      setSending(true)

      const controller = new AbortController()
      abortRef.current = controller

      addLine('user', message)
      setAvatar('thinking')

      try {
        const response =
          await titanAssistantApi.sendMessage(
            {
              conversationId,
              message,
              module: page.module,
              workspace: activeWorkspaceId,
              route: pageRoute,
            },
            controller.signal,
          )

        if (!mounted.current) return

        setConversationId(response.conversationId)

        addLine(
          'assistant',
          response.answer &&
            response.answer.trim()
            ? response.answer
            : 'No recibí una respuesta del asistente.',
          {
            invocations: response.toolInvocations,
            cancelled: response.cancelled,
            pendingAction:
              response.pendingAction ?? undefined,
            pendingState: response.pendingAction
              ? 'waiting'
              : undefined,
            downloads:
              response.downloads &&
              response.downloads.length > 0
                ? response.downloads
                : undefined,
          },
        )

        if (response.cancelled) {
          setAvatar('warning', 2600)
        } else {
          setAvatar('talking', 2600)
        }

        setConnection(
          response.provider === 'none'
            ? 'offline'
            : 'online',
        )
      } catch (cause) {
        if (!mounted.current) return

        const failure = describeTitanFailure(cause)

        if (failure.kind === 'cancelled') {
          addLine('assistant', 'Consulta cancelada.', {
            cancelled: true,
          })
          setAvatar('idle', 1200)
        } else {
          setError(failure.message)
          addLine('assistant', failure.message, {
            failed: true,
          })
          setAvatar('error', 3400)

          if (
            failure.kind === 'unavailable' ||
            failure.kind === 'network'
          ) {
            setConnection('offline')
          }

          if (
            failure.kind === 'forbidden' ||
            failure.kind === 'unauthorized'
          ) {
            setConnection('forbidden')
          }
        }
      } finally {
        if (mounted.current) {
          setSending(false)
          abortRef.current = null
        }
      }
    },
    [
      input,
      sending,
      conversationId,
      page.module,
      pageRoute,
      activeWorkspaceId,
      addLine,
      setAvatar,
    ],
  )

  const cancel = useCallback(() => {
    abortRef.current?.abort()
  }, [])

  const openHistory = useCallback(async () => {
    setScreen('history')
    setLoadingHistory(true)
    setError('')

    try {
      const items =
        await titanAssistantApi.listConversations()

      if (mounted.current) {
        setHistory(items)
      }
    } catch (cause) {
      if (mounted.current) {
        setError(
          describeTitanFailure(cause).message,
        )
      }
    } finally {
      if (mounted.current) {
        setLoadingHistory(false)
      }
    }
  }, [])

  const openConversation = useCallback(
    async (id: string) => {
      setLoadingHistory(true)
      setError('')

      try {
        const conversation =
          await titanAssistantApi.getConversation(id)

        if (!mounted.current) return

        const restored: ChatLine[] =
          conversation.entries.map(
            (entry, index) => ({
              id: index + 1,
              role:
                entry.role === 'user'
                  ? 'user'
                  : 'assistant',
              content: entry.content,
              invocations: entry.toolInvocations,
            }),
          )

        nextId.current = restored.length
        setLines(restored)
        setConversationId(conversation.id)
        setScreen('chat')
      } catch (cause) {
        if (mounted.current) {
          setError(
            describeTitanFailure(cause).message,
          )
        }
      } finally {
        if (mounted.current) {
          setLoadingHistory(false)
        }
      }
    },
    [],
  )

  const removeConversation = useCallback(
    async (id: string) => {
      try {
        await titanAssistantApi.deleteConversation(id)

        if (!mounted.current) return

        setHistory((current) =>
          current.filter((item) => item.id !== id),
        )

        if (conversationId === id) {
          setConversationId(null)
          setLines([])
        }
      } catch (cause) {
        if (mounted.current) {
          setError(
            describeTitanFailure(cause).message,
          )
        }
      }
    },
    [conversationId],
  )

  const startNew = useCallback(() => {
    abortRef.current?.abort()
    setConversationId(null)
    setLines([])
    setError('')
    setInput('')
    setScreen('chat')
    inputRef.current?.focus()
  }, [])

  function handleInputKeyDown(
    event: KeyboardEvent<HTMLTextAreaElement>,
  ) {
    if (
      event.key === 'Enter' &&
      !event.shiftKey &&
      !event.nativeEvent.isComposing
    ) {
      event.preventDefault()
      void send()
    }
  }

  const statusText =
    connection === 'connecting'
      ? 'Conectando con el asistente…'
      : connection === 'forbidden'
        ? 'Asistente no habilitado para tu cuenta'
        : connection === 'offline'
          ? 'Sin conexión con el asistente'
          : `${capabilities?.provider ?? 'Asistente'} · ${
              capabilities?.model || 'modelo activo'
            }`

  const moduleUnavailable =
    moduleInfo !== null && !moduleInfo.available

  // Solo lo que corresponde al módulo actual: así Titan no aparenta
  // estar en mesa de ayuda cuando el usuario está en otro módulo.
  const moduleTools = (capabilities?.tools ?? []).filter(
    (tool) => toolAppliesTo(tool, moduleKey),
  )
  const moduleReads = moduleTools.filter(
    (tool) => toolKindOf(tool.kind) === 'read',
  )
  const moduleActions = moduleTools.filter(
    (tool) => toolKindOf(tool.kind) === 'action',
  )
  const moduleDenied = (
    capabilities?.unauthorizedTools ?? []
  ).filter((tool) => toolAppliesTo(tool, moduleKey))

  const toolCount = moduleTools.length

  return createPortal(
    <section
      className="titan-agent-chat"
      data-titan-blocking="true"
      aria-label="Conversación con Titan"
    >
      <header className="titan-agent-chat__header">
        <div
          className="titan-agent-chat__avatar"
          aria-hidden="true"
        >
          <Bot size={24} />
        </div>

        <div className="titan-agent-chat__identity">
          <strong>Titan Assistant</strong>
          <span>
            {firstName} · {moduleName}
          </span>
        </div>

        {screen === 'chat' ? (
          <button
            className="titan-agent-chat__icon"
            type="button"
            aria-label="Historial de conversaciones"
            onClick={() => void openHistory()}
          >
            <History size={17} />
          </button>
        ) : (
          <button
            className="titan-agent-chat__icon"
            type="button"
            aria-label="Volver a la conversación"
            onClick={() => setScreen('chat')}
          >
            <ArrowLeft size={18} />
          </button>
        )}

        <button
          className="titan-agent-chat__close"
          type="button"
          aria-label="Cerrar conversación"
          onClick={onClose}
        >
          <X size={18} />
        </button>
      </header>

      <div
        className={
          'titan-agent-chat__status ' +
          `titan-agent-chat__status--${connection}`
        }
      >
        <span
          className="titan-agent-chat__status-dot"
          aria-hidden="true"
        />
        <span className="titan-agent-chat__status-text">
          {statusText}
        </span>

        {toolCount > 0 && (
          <span className="titan-agent-chat__status-tools">
            <ShieldCheck size={12} />
            {moduleReads.length} consultas
            {moduleActions.length > 0 &&
              ` · ${moduleActions.length} acciones`}
          </span>
        )}
      </div>

      {connection === 'offline' &&
        connectionError && (
          <div
            className="titan-agent-chat__connection"
            role="status"
          >
            <WifiOff size={13} />
            <span>{connectionError}</span>

            <button
              type="button"
              onClick={retry}
            >
              <RefreshCw size={12} />
              Reintentar
            </button>
          </div>
        )}

      {connection === 'forbidden' && (
        <div
          className="titan-agent-chat__connection titan-agent-chat__connection--denied"
          role="alert"
        >
          <AlertCircle size={13} />
          <span>{connectionError}</span>
        </div>
      )}

      {screen === 'history' ? (
        <div
          className="titan-agent-chat__history"
          role="list"
          aria-label="Conversaciones anteriores"
        >
          <button
            className="titan-agent-chat__history-new"
            type="button"
            onClick={startNew}
          >
            <Plus size={14} />
            Nueva conversación
          </button>

          {loadingHistory && (
            <div className="titan-agent-chat__history-empty">
              Cargando historial…
            </div>
          )}

          {!loadingHistory &&
            history.length === 0 && (
              <div className="titan-agent-chat__history-empty">
                Sin conversaciones previas en esta
                sesión.
              </div>
            )}

          {history.map((item) => (
            <div
              key={item.id}
              className="titan-agent-chat__history-item"
            >
              <button
                type="button"
                className="titan-agent-chat__history-open"
                onClick={() =>
                  void openConversation(item.id)
                }
              >
                <strong>
                  {item.title || 'Conversación'}
                </strong>
                <span>
                  {item.messageCount} mensajes
                </span>
              </button>

              <button
                type="button"
                className="titan-agent-chat__history-delete"
                aria-label="Eliminar conversación"
                onClick={() =>
                  void removeConversation(item.id)
                }
              >
                <Trash2 size={14} />
              </button>
            </div>
          ))}
        </div>
      ) : (
        <>
          <div
            className="titan-agent-chat__messages"
            role="log"
            aria-live="polite"
            aria-label="Mensajes de Titan"
          >
            {lines.length === 0 && !sending && (
              <div className="titan-agent-chat__empty">
                <Sparkles size={16} />
                <div>
                  <p>
                    Hola, {firstName}. Estás en{' '}
                    <strong>{moduleName}</strong>
                    {moduleInfo?.purpose
                      ? `: ${moduleInfo.purpose}`
                      : '.'}
                  </p>

                  {moduleUnavailable ? (
                    <p>
                      Titan no atiende este módulo.
                    </p>
                  ) : (
                    <>
                      {(moduleReads.length > 0 ||
                        moduleActions.length > 0) && (
                        <p>
                          Aquí puedo:{' '}
                          {[
                            ...moduleReads,
                            ...moduleActions,
                          ]
                            .map((tool) =>
                              toolKindOf(tool.kind) ===
                              'action'
                                ? `${tool.title.toLowerCase()} (con tu confirmación)`
                                : tool.title.toLowerCase(),
                            )
                            .join(' · ')}
                          .
                        </p>
                      )}

                      {moduleReads.length === 0 &&
                        moduleActions.length === 0 && (
                          <p>
                            En este módulo puedo orientarte
                            sobre cómo usar la pantalla.
                          </p>
                        )}

                      {moduleDenied.length > 0 && (
                        <p className="titan-agent-chat__denied">
                          <Lock size={11} /> Tu rol no
                          permite:{' '}
                          {moduleDenied
                            .map((tool) =>
                              tool.title.toLowerCase(),
                            )
                            .join(' · ')}
                          .
                        </p>
                      )}

                      {(moduleInfo?.suggestions ?? [])
                        .length > 0 && (
                        <div
                          className="titan-agent-chat__suggestions"
                          aria-label="Sugerencias"
                        >
                          {moduleInfo?.suggestions.map(
                            (suggestion) => (
                              <button
                                key={suggestion}
                                type="button"
                                disabled={
                                  connection !== 'online'
                                }
                                onClick={() =>
                                  void send(
                                    undefined,
                                    suggestion,
                                  )
                                }
                              >
                                {suggestion}
                              </button>
                            ),
                          )}
                        </div>
                      )}
                    </>
                  )}
                </div>
              </div>
            )}

            {lines.map((line) => (
              <MessageLine
                key={line.id}
                line={line}
                onResolve={(target, confirm) =>
                  void resolveAction(target, confirm)
                }
              />
            ))}

            {sending && (
              <div className="titan-agent-chat__message titan-agent-chat__message--assistant">
                <div className="titan-agent-chat__bubble titan-agent-chat__thinking">
                  <span className="titan-agent-chat__thinking-dots">
                    <i />
                    <i />
                    <i />
                  </span>
                  Procesando tu consulta…
                </div>
              </div>
            )}

            <div ref={endRef} />
          </div>

          {error && (
            <div
              className="titan-agent-chat__error"
              role="alert"
            >
              <AlertCircle size={14} />
              <span>{error}</span>
            </div>
          )}

          <form
            className="titan-agent-chat__composer"
            onSubmit={(event) => void send(event)}
          >
            <textarea
              ref={inputRef}
              className="titan-agent-chat__input"
              aria-label="Mensaje para Titan"
              value={input}
              onChange={(event) =>
                setInput(event.target.value)
              }
              onKeyDown={handleInputKeyDown}
              maxLength={1500}
              rows={1}
              disabled={moduleUnavailable}
              placeholder={
                moduleUnavailable
                  ? 'Titan no atiende este módulo'
                  : `Pregúntame sobre ${moduleName}…`
              }
            />

            {sending ? (
              <button
                className="titan-agent-chat__send titan-agent-chat__send--stop"
                type="button"
                aria-label="Cancelar consulta"
                onClick={cancel}
              >
                <Square size={16} />
              </button>
            ) : (
              <button
                className="titan-agent-chat__send"
                type="submit"
                aria-label="Enviar mensaje"
                disabled={input.trim().length < 2}
              >
                <Send size={18} />
              </button>
            )}
          </form>

          <div className="titan-agent-chat__hint">
            Enter para enviar · Shift + Enter para nueva
            línea · Las acciones siempre piden tu
            confirmación
          </div>
        </>
      )}
    </section>,
    document.body,
  )
}
