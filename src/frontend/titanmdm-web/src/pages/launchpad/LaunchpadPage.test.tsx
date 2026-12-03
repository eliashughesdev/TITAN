import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'

vi.mock('../../auth/AuthContext', () => ({
  useAuth: () => ({
    user: { firstName: 'Elias' },
    hasPermission: () => true,
  }),
}))

import { LaunchpadPage } from './LaunchpadPage'

function renderPage() {
  return render(
    <MemoryRouter>
      <LaunchpadPage />
    </MemoryRouter>,
  )
}

describe('Inicio: tarjetas de módulos 3D de vidrio', () => {
  it('cada módulo disponible es una tarjeta de vidrio con brillo', () => {
    renderPage()

    const cards = screen.getAllByRole('button', { name: /^Abrir / })

    expect(cards.length).toBeGreaterThanOrEqual(6)

    for (const card of cards) {
      expect(card).toHaveClass('launchpad-card--glass')
      expect(card.querySelector('.launchpad-card__shine')).not.toBeNull()
    }
  })

  it('el brillo sigue al puntero', () => {
    renderPage()

    const card = screen.getAllByRole('button', { name: /^Abrir / })[0]
    card.getBoundingClientRect = () =>
      ({ left: 0, top: 0, width: 200, height: 100, right: 200, bottom: 100, x: 0, y: 0, toJSON: () => ({}) }) as DOMRect

    fireEvent.pointerMove(card, { clientX: 50, clientY: 25 })

    expect(card.style.getPropertyValue('--shine-x')).toBe('25.0%')
    expect(card.style.getPropertyValue('--shine-y')).toBe('25.0%')
  })

  it('el estilo respeta movimiento reducido', () => {
    const css = readFileSync(resolve(__dirname, 'LaunchpadPage.css'), 'utf8')

    expect(css).toMatch(/\.launchpad-card--glass\s*\{[^}]*backdrop-filter/)
    expect(css).toMatch(/prefers-reduced-motion: reduce\)\s*\{\s*\.launchpad-card--glass/)
  })
})
