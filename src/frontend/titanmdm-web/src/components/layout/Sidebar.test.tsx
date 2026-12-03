import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'

vi.mock('../../auth/AuthContext', () => ({
  useAuth: () => ({
    hasPermission: () => true,
    hasAnyPermission: () => true,
    user: { permissions: [] },
  }),
}))

vi.mock('../../workspace/WorkspaceContext', () => ({
  useWorkspace: () => ({ activeWorkspaceId: 'windows' }),
}))

import { Sidebar } from './Sidebar'

describe('Sidebar: contraer y expandir', () => {
  it('contraído muestra el botón Expandir menú y lo ejecuta', () => {
    const onToggle = vi.fn()

    render(
      <MemoryRouter>
        <Sidebar collapsed onToggle={onToggle} />
      </MemoryRouter>,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Expandir menú' }))

    expect(onToggle).toHaveBeenCalledTimes(1)
  })

  it('expandido muestra Contraer menú', () => {
    render(
      <MemoryRouter>
        <Sidebar collapsed={false} onToggle={() => undefined} />
      </MemoryRouter>,
    )

    expect(screen.getByRole('button', { name: 'Contraer menú' })).toBeInTheDocument()
  })

  it('la hoja de estilos no oculta el botón cuando el menú está contraído', () => {
    const css = readFileSync(resolve(__dirname, '../../styles/titan-shell.css'), 'utf8')
    const rule = css.match(/\.sidebar--collapsed\s+\.sidebar__collapse\s*\{([^}]*)\}/)

    expect(rule).not.toBeNull()
    expect(rule![1]).not.toMatch(/display:\s*none/)
    expect(rule![1]).toMatch(/display:\s*grid/)
  })
})
