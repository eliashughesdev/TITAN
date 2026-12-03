import { describe, expect, it } from 'vitest'
import { render, screen } from '@testing-library/react'

import { AssignmentStatusCell } from './AssignmentStatusCell'

describe('estado de la asignación del launcher', () => {
  it('muestra el motivo cuando falló', () => {
    render(
      <AssignmentStatusCell
        status="Failed"
        tone="danger"
        errorMessage="INVALID_LAUNCHER_POLICY: La configuración del Titan Launcher no es válida."
      />,
    )

    expect(screen.getByText('Failed')).toBeInTheDocument()
    expect(screen.getByText(/INVALID_LAUNCHER_POLICY/)).toBeInTheDocument()
  })

  it('sin error solo muestra el estado', () => {
    const { container } = render(<AssignmentStatusCell status="Applied" tone="success" />)

    expect(screen.getByText('Applied')).toBeInTheDocument()
    expect(container.querySelector('.launcher-assignment-error')).toBeNull()
  })
})
