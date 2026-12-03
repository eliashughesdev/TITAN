import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { isChunkLoadError } from './chunkLoadError'
import { ErrorBoundary } from './ErrorBoundary'

const control = { fail: true }

function Unstable() {
  if (control.fail) {
    throw new Error('render roto')
  }

  return <p>contenido del módulo</p>
}

describe('ErrorBoundary', () => {
  beforeEach(() => {
    control.fail = true
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('renderiza los hijos sin cambios cuando no hay error', () => {
    control.fail = false

    render(
      <ErrorBoundary>
        <Unstable />
      </ErrorBoundary>,
    )

    expect(screen.getByText('contenido del módulo')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('muestra un aviso en lugar de dejar la pantalla en blanco', () => {
    render(
      <ErrorBoundary>
        <Unstable />
      </ErrorBoundary>,
    )

    expect(screen.getByRole('alert')).toHaveTextContent('No se pudo mostrar esta sección')
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Recargar página' })).toBeInTheDocument()
  })

  it('Reintentar vuelve a montar el módulo', () => {
    render(
      <ErrorBoundary>
        <Unstable />
      </ErrorBoundary>,
    )

    control.fail = false
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(screen.getByText('contenido del módulo')).toBeInTheDocument()
  })

  it('se limpia solo al cambiar resetKey (navegar a otra ruta)', () => {
    const { rerender } = render(
      <ErrorBoundary resetKey="/devices">
        <Unstable />
      </ErrorBoundary>,
    )

    expect(screen.getByRole('alert')).toBeInTheDocument()

    control.fail = false
    rerender(
      <ErrorBoundary resetKey="/helpdesk">
        <Unstable />
      </ErrorBoundary>,
    )

    expect(screen.getByText('contenido del módulo')).toBeInTheDocument()
  })

  it('ofrece recargar cuando falla la descarga de un chunk tras un despliegue', () => {
    function Outdated(): never {
      throw new TypeError('Failed to fetch dynamically imported module: /assets/Page-abc.js')
    }

    render(
      <ErrorBoundary>
        <Outdated />
      </ErrorBoundary>,
    )

    expect(screen.getByRole('alert')).toHaveTextContent('Hay una versión nueva de TitanMDM')
    expect(screen.queryByRole('button', { name: 'Reintentar' })).not.toBeInTheDocument()
  })
})

describe('isChunkLoadError', () => {
  it('reconoce errores de import dinámico', () => {
    expect(isChunkLoadError(new TypeError('Failed to fetch dynamically imported module: x'))).toBe(true)
    expect(isChunkLoadError(new TypeError('Importing a module script failed.'))).toBe(true)
  })

  it('ignora errores normales y valores que no son Error', () => {
    expect(isChunkLoadError(new Error('otro'))).toBe(false)
    expect(isChunkLoadError('Failed to fetch dynamically imported module')).toBe(false)
  })
})
