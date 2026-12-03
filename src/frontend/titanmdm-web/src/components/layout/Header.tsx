import {
  Bell,
  ChevronDown,
  Download,
  Grid2X2,
  LogOut,
  Search,
  ShieldCheck,
} from 'lucide-react'

import {
  useEffect,
  useRef,
  useState,
} from 'react'

import {
  useNavigate,
} from 'react-router-dom'

import {
  useAuth,
} from '../../auth/AuthContext'

import {
  useWorkspace,
} from '../../workspace/WorkspaceContext'

import {
  useNotifications,
} from '../../notifications/NotificationContext'

import {
  isStandalone,
  useInstallPrompt,
} from '../../pwa/pwa'

import {
  InstallAppDialog,
} from '../../pwa/InstallAppDialog'

function relativeTime(iso: string): string {
  const diffMinutes = Math.round((Date.now() - new Date(iso).getTime()) / 60000)
  if (!Number.isFinite(diffMinutes)) return ''
  if (diffMinutes < 1) return 'ahora'
  if (diffMinutes < 60) return `hace ${diffMinutes} min`
  const hours = Math.round(diffMinutes / 60)
  if (hours < 24) return `hace ${hours} h`
  return `hace ${Math.round(hours / 24)} d`
}

export function Header() {
  const {
    user,
    logout,
  } =
    useAuth()

  const installPrompt =
    useInstallPrompt()

  const [installOpen, setInstallOpen] =
    useState(false)

  const {
    activeModule,
    clearWorkspace,
  } =
    useWorkspace()

  const navigate =
    useNavigate()

  const {
    items: notifications,
    unreadCount,
    unavailableSources,
    error: notificationsError,
    isRead,
    markRead,
    markAllRead,
  } =
    useNotifications()

  const [
    menuOpen,
    setMenuOpen,
  ] =
    useState(false)

  const [
    notificationsOpen,
    setNotificationsOpen,
  ] =
    useState(false)

  const userMenuRef =
    useRef<HTMLDivElement>(
      null,
    )

  const notificationsRef =
    useRef<HTMLDivElement>(
      null,
    )

  const initials =
    `${user?.firstName?.[0] ?? ''}${user?.lastName?.[0] ?? ''}`
      .toUpperCase()
    ||
    'T'

  const fullName =
    `${user?.firstName ?? ''} ${user?.lastName ?? ''}`
      .trim()
    ||
    'Usuario TitanMDM'

  const role =
    user?.roles?.[0]
    ??
    'Usuario'

  /*
   * ============================================================
   * OUTSIDE CLICK
   * ============================================================
   */

  useEffect(
    () => {
      function handleOutsideClick(
        event: MouseEvent,
      ) {
        const target =
          event.target as Node

        if (
          userMenuRef.current
          &&
          !userMenuRef.current.contains(
            target,
          )
        ) {
          setMenuOpen(
            false,
          )
        }

        if (
          notificationsRef.current
          &&
          !notificationsRef.current.contains(
            target,
          )
        ) {
          setNotificationsOpen(
            false,
          )
        }
      }

      document.addEventListener(
        'mousedown',
        handleOutsideClick,
      )

      return () => {
        document.removeEventListener(
          'mousedown',
          handleOutsideClick,
        )
      }
    },
    [],
  )

  /*
   * ============================================================
   * GLOBAL SEARCH SHORTCUT
   * ============================================================
   */

  useEffect(
    () => {
      function handleShortcut(
        event:
          KeyboardEvent,
      ) {
        if (
          (
            event.ctrlKey
            ||
            event.metaKey
          )
          &&
          event.key
            .toLowerCase() ===
            'k'
        ) {
          event.preventDefault()

          document
            .querySelector<HTMLInputElement>(
              '#titan-global-search',
            )
            ?.focus()
        }
      }

      window.addEventListener(
        'keydown',
        handleShortcut,
      )

      return () => {
        window.removeEventListener(
          'keydown',
          handleShortcut,
        )
      }
    },
    [],
  )

  /*
   * ============================================================
   * WORKSPACE CHANGE
   * ============================================================
   */

  const returnToWorkspace =
    () => {
      clearWorkspace()

      navigate(
        '/',
      )
    }

  const ModuleIcon =
    activeModule?.icon
    ??
    Grid2X2

  return (
    <header className="app-header">
      {/* ======================================================
          WORKSPACE
         ====================================================== */}

      <div className="app-header__left">
        <button
          type="button"
          className="header-workspace"
          onClick={
            returnToWorkspace
          }
          title="Cambiar espacio de trabajo"
        >
          <div className="header-workspace__icon">
            <ModuleIcon
              size={17}
            />
          </div>

          <div className="app-header__title">
            <strong>
              {activeModule?.title ??
                'Titan Workspace'}
            </strong>

            <span>
              {activeModule
                ? 'Cambiar módulo'
                : 'Centro de trabajo'}
            </span>
          </div>
        </button>
      </div>

      {/* ======================================================
          SEARCH
         ====================================================== */}

      <div className="app-header__search">
        <Search
          size={18}
        />

        <input
          id="titan-global-search"
          type="search"
          autoComplete="off"
          aria-label="Búsqueda global"
          placeholder={
            activeModule
              ? `Buscar en ${activeModule.shortTitle}...`
              : 'Buscar en TitanMDM...'
          }
        />

        <kbd className="app-header__shortcut">
          Ctrl + K
        </kbd>
      </div>

      {/* ======================================================
          ACTIONS
         ====================================================== */}

      <div className="app-header__actions">
        {!isStandalone() && (
          <button
            type="button"
            className="header-icon-button"
            aria-label="Instalar TitanMDM como aplicación"
            title="Instalar TitanMDM como aplicación"
            onClick={() => {
              // Instalación nativa si el navegador la ofrece (Android,
              // Edge/Chrome); en iOS y demás casos, guía en un modal.
              if (installPrompt.available) {
                void installPrompt.install()
              } else {
                setInstallOpen(true)
              }
            }}
          >
            <Download
              size={19}
            />
          </button>
        )}

        <InstallAppDialog
          open={installOpen}
          onClose={() => setInstallOpen(false)}
        />

        <div
          className="header-notifications"
          ref={
            notificationsRef
          }
        >
          <button
            type="button"
            className="header-icon-button"
            data-titan-anchor="header.notifications"
            aria-label="Notificaciones"
            aria-expanded={
              notificationsOpen
            }
            onClick={() => {
              setNotificationsOpen(
                current =>
                  !current,
              )

              setMenuOpen(
                false,
              )
            }}
          >
            <Bell
              size={19}
            />

            {unreadCount > 0 && (
              <span
                className="header-notification-dot"
                aria-hidden="true"
              />
            )}
          </button>

          {notificationsOpen && (
            <div className="notification-dropdown">
              <div className="notification-dropdown__header">
                <div>
                  <strong>
                    Notificaciones
                  </strong>

                  <span>
                    Centro de alertas TitanMDM
                  </span>
                </div>

                <span className="notification-count">
                  {unreadCount}
                </span>
              </div>

              {notifications.length === 0 ? (
                <div className="notification-empty">
                  <div className="notification-empty__icon">
                    <ShieldCheck
                      size={22}
                    />
                  </div>

                  <strong>
                    {notificationsError ? 'Sin conexión con alertas' : 'Todo está bajo control'}
                  </strong>

                  <span>
                    {notificationsError || 'No existen alertas pendientes.'}
                  </span>
                </div>
              ) : (
                <ul className="notification-list">
                  {notifications.map(item => (
                    <li key={item.id}>
                      <button
                        type="button"
                        className={
                          isRead(item.id)
                            ? 'notification-item notification-item--read'
                            : 'notification-item'
                        }
                        onClick={() => {
                          markRead(item.id)
                          setNotificationsOpen(false)
                          if (item.link) navigate(item.link)
                        }}
                      >
                        <span
                          className={`notification-item__dot notification-item__dot--${item.severity}`}
                          aria-hidden="true"
                        />
                        <span className="notification-item__text">
                          <strong>{item.title}</strong>
                          <span>{item.message}</span>
                          <time dateTime={item.occurredAtUtc}>{relativeTime(item.occurredAtUtc)}</time>
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}

              <div className="notification-dropdown__footer">
                <span>
                  {unavailableSources.length > 0
                    ? `Sin datos de: ${unavailableSources.join(', ')}`
                    : 'Actualizado cada 30 s'}
                </span>
                <button
                  type="button"
                  disabled={unreadCount === 0}
                  onClick={markAllRead}
                >
                  Marcar todo como leído
                </button>
              </div>
            </div>
          )}
        </div>

        <div className="header-divider" />

        {/* ====================================================
            USER
           ==================================================== */}

        <div
          className="user-menu-container"
          ref={
            userMenuRef
          }
        >
          <button
            type="button"
            className="user-menu-trigger"
            data-titan-anchor="header.user"
            aria-expanded={
              menuOpen
            }
            onClick={() => {
              setMenuOpen(
                current =>
                  !current,
              )

              setNotificationsOpen(
                false,
              )
            }}
          >
            <div className="app-header__avatar">
              {initials}
            </div>

            <div className="app-header__user-info">
              <strong>
                {fullName}
              </strong>

              <span>
                {role}
              </span>
            </div>

            <ChevronDown
              size={16}
              className={
                menuOpen
                  ? 'user-menu-chevron user-menu-chevron--open'
                  : 'user-menu-chevron'
              }
            />
          </button>

          {menuOpen && (
            <div className="user-dropdown">
              <div className="user-dropdown__profile">
                <div className="user-dropdown__avatar">
                  {initials}
                </div>

                <div>
                  <strong>
                    {fullName}
                  </strong>

                  <span>
                    {user?.email}
                  </span>
                </div>
              </div>

              <div className="user-dropdown__role">
                <ShieldCheck
                  size={15}
                />

                <span>
                  Sesión activa como
                  <strong>
                    {' '}
                    {role}
                  </strong>
                </span>
              </div>

              <div className="user-dropdown__divider" />

              {/*
                Guía en un modal (sin navegar): el certificado se descarga
                de /api/pwa/root-ca en el mismo origen, sea IP, Tailscale
                o nombre.
              */}
              <button
                type="button"
                className="user-dropdown__logout user-dropdown__item--neutral"
                onClick={() => {
                  setMenuOpen(false)
                  setInstallOpen(true)
                }}
              >
                <Download
                  size={17}
                />

                Certificado e instalar app
              </button>

              <button
                type="button"
                className="user-dropdown__logout"
                onClick={() =>
                  void logout()
                }
              >
                <LogOut
                  size={17}
                />

                Cerrar sesión
              </button>
            </div>
          )}
        </div>
      </div>
    </header>
  )
}