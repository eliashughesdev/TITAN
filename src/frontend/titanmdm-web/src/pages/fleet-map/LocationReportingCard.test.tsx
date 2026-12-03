import { beforeEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'

const auth = vi.hoisted(() => ({ canManage: true }))

vi.mock('../../auth/AuthContext', () => ({
  useAuth: () => ({ hasPermission: () => auth.canManage }),
}))

vi.mock('../../api/locationApi', () => ({
  locationApi: {
    getReportingPolicy: vi.fn(),
    updateReportingPolicy: vi.fn(),
  },
}))

import { locationApi } from '../../api/locationApi'
import { LocationReportingCard } from './LocationReportingCard'

describe('Reporte automático de ubicación', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    auth.canManage = true
  })

  it('sin política explica que las handhelds no envían ubicación', async () => {
    vi.mocked(locationApi.getReportingPolicy).mockResolvedValue({ isEnabled: false } as never)

    render(<LocationReportingCard />)

    expect(await screen.findByText(/las handhelds no envían su ubicación/)).toBeInTheDocument()
  })

  it('activar guarda la política con el intervalo elegido', async () => {
    vi.mocked(locationApi.getReportingPolicy).mockResolvedValue({ isEnabled: false } as never)
    vi.mocked(locationApi.updateReportingPolicy).mockResolvedValue({
      id: 'p1',
      isEnabled: true,
      reportingIntervalMinutes: 10,
      retentionDays: 30,
    })

    render(<LocationReportingCard />)
    await screen.findByText(/no envían su ubicación/)

    fireEvent.change(screen.getByLabelText('Intervalo de reporte'), { target: { value: '10' } })
    fireEvent.click(screen.getByRole('switch', { name: 'Activar reporte automático de ubicación' }))

    await waitFor(() =>
      expect(locationApi.updateReportingPolicy).toHaveBeenCalledWith({
        isEnabled: true,
        reportingIntervalMinutes: 10,
        retentionDays: 30,
      }),
    )
    expect(await screen.findByText(/Reporte activo cada 10 min/)).toBeInTheDocument()
  })

  it('sin permiso no permite cambiarla', async () => {
    auth.canManage = false
    vi.mocked(locationApi.getReportingPolicy).mockResolvedValue({
      id: 'p1',
      isEnabled: true,
      reportingIntervalMinutes: 20,
      retentionDays: 30,
    })

    render(<LocationReportingCard />)

    expect(await screen.findByText(/Activo · cada 20 min/)).toBeInTheDocument()
    expect(screen.getByRole('switch', { name: 'Activar reporte automático de ubicación' })).toBeDisabled()
    expect(screen.getByText(/Tu rol no permite/)).toBeInTheDocument()
  })
})
