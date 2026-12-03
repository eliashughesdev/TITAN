import { Component, type ErrorInfo, type ReactNode } from 'react'

import { isChunkLoadError } from './chunkLoadError'

import './ErrorBoundary.css'

/*
 * Captura errores de render para que un fallo en un modulo no deje la
 * aplicacion en blanco. No cambia rutas, permisos ni datos: solo muestra
 * un aviso con "Reintentar" (vuelve a montar el modulo) y "Recargar".
 *
 * resetKey: al cambiar (p. ej. la ruta) el boundary se limpia solo, asi
 * navegar a otro modulo desde el menu recupera la pantalla.
 */

interface ErrorBoundaryProps {
  children: ReactNode
  resetKey?: string
  /** 'page' muestra el aviso dentro del layout; 'app' a pantalla completa. */
  variant?: 'page' | 'app'
}

interface ErrorBoundaryState {
  error: Error | null
}

export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { error: null }

  static getDerivedStateFromError(error: Error): ErrorBoundaryState {
    return { error }
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('[TitanMDM] Error de interfaz capturado', error, info.componentStack)
  }

  componentDidUpdate(previous: ErrorBoundaryProps) {
    if (this.state.error && previous.resetKey !== this.props.resetKey) {
      this.setState({ error: null })
    }
  }

  private readonly retry = () => {
    this.setState({ error: null })
  }

  private readonly reload = () => {
    window.location.reload()
  }

  render() {
    const { error } = this.state

    if (!error) {
      return this.props.children
    }

    const outdated = isChunkLoadError(error)

    return (
      <div
        className={`titan-error-boundary titan-error-boundary--${this.props.variant ?? 'page'}`}
        role="alert"
      >
        <strong className="titan-error-boundary__title">
          {outdated ? 'Hay una versión nueva de TitanMDM' : 'No se pudo mostrar esta sección'}
        </strong>
        <p className="titan-error-boundary__text">
          {outdated
            ? 'Recargue la página para descargar la versión actualizada.'
            : 'Ocurrió un error inesperado en la interfaz. Sus datos no se modificaron.'}
        </p>
        <div className="titan-error-boundary__actions">
          {!outdated && (
            <button type="button" className="titan-error-boundary__button" onClick={this.retry}>
              Reintentar
            </button>
          )}
          <button
            type="button"
            className="titan-error-boundary__button titan-error-boundary__button--primary"
            onClick={this.reload}
          >
            Recargar página
          </button>
        </div>
      </div>
    )
  }
}
