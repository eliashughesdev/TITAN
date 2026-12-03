import { beforeEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'

import type { ReportsOverview } from '../../types/reports'
import { reportLinks } from './reportLinks'

const mocks = vi.hoisted(() => ({
  workspace: 'windows' as string | null,
}))

vi.mock('../../api/reportsApi', () => ({
  reportsApi: {
    getOverview: vi.fn(),
    exportDevicesCsv: vi.fn(),
  },
}))

vi.mock('../../workspace/WorkspaceContext', () => ({
  useOptionalWorkspace: () => ({ activeWorkspaceId: mocks.workspace }),
}))

import { reportsApi } from '../../api/reportsApi'
import { ReportsPage } from './ReportsPage'

const overview: ReportsOverview = {
  generatedAtUtc: '2026-12-03T12:00:00Z',
  fleet: {
    totalDevices: 40,
    onlineDevices: 30,
    offlineDevices: 10,
    managedDevices: 38,
    unmanagedDevices: 2,
    windowsDevices: 25,
    androidDevices: 15,
    compliantDevices: 33,
    nonCompliantDevices: 7,
    quarantinedDevices: 0,
  },
  commands: {
    totalLast30Days: 200,
    successful: 180,
    failed: 15,
    timeout: 3,
    cancelled: 2,
    active: 0,
    successRate: 90,
  },
  security: {
    evaluatedDevices: 38,
    averageComplianceScore: 82,
    criticalRiskDevices: 1,
    highRiskDevices: 4,
  },
  operatingSystems: [{ label: 'Windows 11 Pro', value: 20 }],
  departments: [{ label: 'Almacén', value: 12 }],
  commandTypes: [{ label: 'PING', value: 50 }],
}

function Location() {
  const location = useLocation()
  return <output data-testid="location">{location.pathname + location.search}</output>
}

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/reports?workspace=windows']}>
      <Routes>
        <Route path="/reports" element={<ReportsPage />} />
        <Route path="*" element={<Location />} />
      </Routes>
    </MemoryRouter>,
  )
}

describe('ReportsPage (dashboard premium)', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.workspace = 'windows'
    vi.mocked(reportsApi.getOverview).mockResolvedValue(overview)
  })

  it('en Windows muestra los equipos Windows y los indicadores', async () => {
    renderPage()

    expect(
      await screen.findByRole('button', { name: /Equipos Windows: 25/ }),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /En línea: 30/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Tasa de éxito de comandos: 90%/ })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /Score de seguridad: 82%/ })).toBeInTheDocument()
    expect(screen.getByText(/TitanMDM Reporting · Windows/)).toBeInTheDocument()
  })

  it('cada indicador es clickeable y lleva al detalle dentro del módulo', async () => {
    renderPage()

    fireEvent.click(await screen.findByRole('button', { name: /Equipos Windows: 25/ }))

    expect(screen.getByTestId('location')).toHaveTextContent(
      '/devices?workspace=windows&platform=Windows',
    )
  })

  it('riesgo crítico abre Seguridad', async () => {
    renderPage()

    fireEvent.click(await screen.findByRole('button', { name: /Riesgo crítico: 1/ }))

    expect(screen.getByTestId('location')).toHaveTextContent('/security?workspace=windows')
  })

  it('los desgloses tienen acceso al detalle', async () => {
    renderPage()

    fireEvent.click(await screen.findByRole('button', { name: 'Ver detalle de Sistemas operativos' }))

    expect(screen.getByTestId('location')).toHaveTextContent('/devices?workspace=windows')
  })

  it('sin módulo usa el alcance global', async () => {
    mocks.workspace = null
    renderPage()

    expect(await screen.findByRole('button', { name: /Dispositivos: 40/ })).toBeInTheDocument()
  })

  it('reportLinks respeta el módulo', () => {
    expect(reportLinks('android').devices).toBe('/devices?workspace=android&platform=Android')
    expect(reportLinks('global').compliance).toBe('/compliance?workspace=global')
  })
})
