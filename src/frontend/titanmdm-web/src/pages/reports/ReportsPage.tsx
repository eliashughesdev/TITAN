import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type CSSProperties,
  type MouseEvent,
} from 'react'
import { useNavigate } from 'react-router-dom'
import axios from 'axios'
import {
  Activity,
  ArrowUpRight,
  Cpu,
  Download,
  FileSpreadsheet,
  FileText,
  Monitor,
  RefreshCw,
  ShieldAlert,
  ShieldCheck,
  Smartphone,
  Wifi,
  WifiOff,
} from 'lucide-react'

import { useOptionalWorkspace } from '../../workspace/WorkspaceContext'
import { useCountUp } from './useCountUp'
import { reportLinks, type ReportScope } from './reportLinks'

import { reportsApi } from '../../api/reportsApi'
import { downloadWorkbook, type SheetSpec } from '../../utils/spreadsheetExport'
import type {
  ReportsOverview,
  ReportBreakdown,
} from '../../types/reports'

import './ReportsPage.css'

type Row = [string, number | string]

function sections(
  data: ReportsOverview,
): { title: string; rows: Row[] }[] {
  return [
    {
      title: 'Flota',
      rows: [
        ['Dispositivos', data.fleet.totalDevices],
        ['En línea', data.fleet.onlineDevices],
        ['Fuera de línea', data.fleet.offlineDevices],
        ['Windows', data.fleet.windowsDevices],
        ['Android', data.fleet.androidDevices],
        ['Administrados', data.fleet.managedDevices],
        ['No administrados', data.fleet.unmanagedDevices],
        ['Conformes', data.fleet.compliantDevices],
        ['No conformes', data.fleet.nonCompliantDevices],
        ['Cuarentena', data.fleet.quarantinedDevices],
      ],
    },
    {
      title: 'Comandos últimos 30 días',
      rows: [
        ['Total', data.commands.totalLast30Days],
        ['Exitosos', data.commands.successful],
        ['Fallidos', data.commands.failed],
        ['Tiempo agotado', data.commands.timeout],
        ['Cancelados', data.commands.cancelled],
        ['Activos', data.commands.active],
        ['Tasa de éxito', `${data.commands.successRate}%`],
      ],
    },
    {
      title: 'Seguridad',
      rows: [
        ['Evaluados', data.security.evaluatedDevices],
        [
          'Score promedio',
          `${data.security.averageComplianceScore}%`,
        ],
        ['Riesgo crítico', data.security.criticalRiskDevices],
        ['Riesgo alto', data.security.highRiskDevices],
      ],
    },
    {
      title: 'Sistemas operativos',
      rows: data.operatingSystems.map(x => [x.label, x.value]),
    },
    {
      title: 'Departamentos',
      rows: data.departments.map(x => [x.label, x.value]),
    },
    {
      title: 'Tipos de comando',
      rows: data.commandTypes.map(x => [x.label, x.value]),
    },
  ]
}

function failure(error: unknown) {
  if (axios.isAxiosError(error)) {
    const status = error.response?.status

    return status
      ? `El backend respondió HTTP ${status}. Revisa el registro de /api/reports/overview.`
      : 'No se pudo conectar con el backend.'
  }

  return 'No fue posible completar la operación.'
}

export function ReportsPage() {
  const navigate = useNavigate()
  const workspace = useOptionalWorkspace()?.activeWorkspaceId ?? null
  const scope: ReportScope =
    workspace === 'windows' || workspace === 'android'
      ? workspace
      : 'global'
  const links = reportLinks(scope)

  const [data, setData] =
    useState<ReportsOverview | null>(null)
  const [loading, setLoading] = useState(false)
  const [exporting, setExporting] = useState('')
  const [error, setError] = useState('')

  const generation = useRef(0)

  const load = useCallback(async () => {
    const current = ++generation.current

    setLoading(true)
    setError('')

    try {
      const result = await reportsApi.getOverview()

      if (current === generation.current) {
        setData(result)
      }
    } catch (error) {
      if (current === generation.current) {
        setError(failure(error))
      }
    } finally {
      if (current === generation.current) {
        setLoading(false)
      }
    }
  }, [])

  useEffect(() => {
    void load()

    return () => {
      generation.current++
    }
  }, [load])

  async function download(
    format: 'csv' | 'pdf' | 'excel',
  ) {
    if (!data || exporting) return

    setExporting(format)
    setError('')

    const name =
      `TitanMDM-reportes-${new Date().toISOString().slice(0, 10)}`

    try {
      if (format === 'csv') {
        await reportsApi.exportDevicesCsv()
        return
      }

      const groups = sections(data)

      if (format === 'excel') {
        const sheets: SheetSpec[] = [
          {
            name: 'Información',
            rows: [
              ['TitanMDM', 'Reporte global: Windows y Android'],
              [
                'Generado',
                new Date(data.generatedAtUtc).toLocaleString(),
              ],
            ],
          },
        ]

        for (const group of groups) {
          sheets.push({
            name: group.title.slice(0, 31),
            rows: [
              ['Indicador', 'Valor'],
              ...group.rows,
            ],
            columnWidths: [45, 24],
          })
        }

        await downloadWorkbook(`${name}.xlsx`, sheets)
      } else {
        const [
          { jsPDF },
          { default: autoTable },
        ] = await Promise.all([
          import('jspdf'),
          import('jspdf-autotable'),
        ])

        const doc = new jsPDF()

        doc.setFontSize(18)
        doc.text(
          'TitanMDM - Reportes operativos',
          14,
          18,
        )

        doc.setFontSize(10)
        doc.text(
          'Alcance global: Windows y Android',
          14,
          26,
        )
        doc.text(
          `Generado: ${new Date(data.generatedAtUtc).toLocaleString()}`,
          14,
          33,
        )

        let y = 42

        for (const group of groups) {
          if (y > 240) {
            doc.addPage()
            y = 18
          }

          doc.setFontSize(12)
          doc.text(group.title, 14, y)

          autoTable(doc, {
            startY: y + 4,
            head: [['Indicador', 'Valor']],
            body: group.rows,
            theme: 'striped',
            styles: { fontSize: 9 },
            headStyles: {
              fillColor: [37, 99, 235],
            },
            margin: {
              top: 18,
              bottom: 18,
            },
          })

          const table = (
            doc as unknown as {
              lastAutoTable?: { finalY: number }
            }
          ).lastAutoTable

          y = (table?.finalY ?? y + 20) + 14
        }

        doc.save(`${name}.pdf`)
      }
    } catch (error) {
      setError(
        format === 'csv'
          ? failure(error)
          : 'No fue posible generar la exportación.',
      )
    } finally {
      setExporting('')
    }
  }

  const scopeLabel =
    scope === 'windows'
      ? 'Windows'
      : scope === 'android'
        ? 'Android'
        : 'Windows y Android'

  const platformDevices = data
    ? scope === 'windows'
      ? data.fleet.windowsDevices
      : scope === 'android'
        ? data.fleet.androidDevices
        : data.fleet.totalDevices
    : 0

  return (
    <div className={`reports-page reports-page--${scope}`}>
      <header className="reports-hero">
        <div className="reports-hero__aurora" aria-hidden="true" />
        <div className="reports-hero__grid" aria-hidden="true" />

        <div className="reports-hero__copy">
          <span className="reports-hero__eyebrow">
            <Activity size={13} /> TitanMDM Reporting · {scopeLabel}
          </span>
          <h1>Reportes operativos</h1>
          <p>
            Flota, comandos, seguridad y cumplimiento en tiempo
            real. Toca cualquier indicador para ir al detalle.
          </p>
        </div>

        <div className="reports-actions">
          <button
            type="button"
            className="reports-btn reports-btn--ghost"
            disabled={loading}
            onClick={() => void load()}
          >
            <RefreshCw size={15} className={loading ? 'reports-spin' : ''} />
            {loading ? 'Actualizando…' : 'Actualizar'}
          </button>

          <button
            type="button"
            className="reports-btn reports-btn--ghost"
            disabled={!data || !!exporting}
            onClick={() => void download('pdf')}
          >
            <FileText size={15} /> PDF
          </button>

          <button
            type="button"
            className="reports-btn reports-btn--ghost"
            disabled={!data || !!exporting}
            onClick={() => void download('excel')}
          >
            <FileSpreadsheet size={15} /> Excel
          </button>

          <button
            type="button"
            className="reports-btn reports-btn--primary"
            disabled={!data || !!exporting}
            onClick={() => void download('csv')}
          >
            <Download size={15} /> CSV de dispositivos
          </button>
        </div>
      </header>

      {error && (
        <div className="reports-error" role="alert">
          {error}
        </div>
      )}

      {exporting && (
        <p className="reports-status" role="status">
          Preparando exportación {exporting}…
        </p>
      )}

      {!data ? (
        <article className="reports-glass reports-placeholder">
          <p role="status">
            {loading
              ? 'Cargando información del backend…'
              : 'No hay un reporte disponible. Reintenta con Actualizar.'}
          </p>
        </article>
      ) : (
        <>
          <section className="reports-kpis" aria-label="Indicadores principales">
            <KpiCard
              icon={scope === 'android' ? Smartphone : Monitor}
              label={scope === 'global' ? 'Dispositivos' : `Equipos ${scopeLabel}`}
              value={platformDevices}
              hint={`${data.fleet.managedDevices} administrados`}
              tone="blue"
              onOpen={() => navigate(links.devices)}
              delay={0}
            />
            <KpiCard
              icon={Wifi}
              label="En línea"
              value={data.fleet.onlineDevices}
              hint={percent(data.fleet.onlineDevices, data.fleet.totalDevices) + ' de la flota'}
              tone="green"
              onOpen={() => navigate(links.devices)}
              delay={1}
            />
            <KpiCard
              icon={WifiOff}
              label="Fuera de línea"
              value={data.fleet.offlineDevices}
              hint="Requieren revisión"
              tone="amber"
              onOpen={() => navigate(links.devices)}
              delay={2}
            />
            <KpiCard
              icon={ShieldCheck}
              label="Conformes"
              value={data.fleet.compliantDevices}
              hint={`${data.fleet.nonCompliantDevices} no conformes`}
              tone="violet"
              onOpen={() => navigate(links.compliance)}
              delay={3}
            />
            <KpiCard
              icon={ShieldAlert}
              label="Riesgo crítico"
              value={data.security.criticalRiskDevices}
              hint={`${data.security.highRiskDevices} en riesgo alto`}
              tone="red"
              onOpen={() => navigate(links.security)}
              delay={4}
            />
          </section>

          <section className="reports-gauges">
            <Gauge
              label="Tasa de éxito de comandos"
              value={data.commands.successRate}
              caption={`${data.commands.successful} de ${data.commands.totalLast30Days} en 30 días`}
              tone="green"
              onOpen={() => navigate(links.commands)}
            />
            <Gauge
              label="Score de seguridad"
              value={data.security.averageComplianceScore}
              caption={`${data.security.evaluatedDevices} equipos evaluados`}
              tone="violet"
              onOpen={() => navigate(links.security)}
            />
            <PlatformSplit
              windows={data.fleet.windowsDevices}
              android={data.fleet.androidDevices}
              onOpen={platform =>
                navigate(platform === 'windows' ? reportLinks('windows').devices : reportLinks('android').devices)
              }
            />
          </section>

          <div className="reports-grid">
            {sections(data).slice(0, 3).map((group, index) => (
              <article
                key={group.title}
                className="reports-glass reports-panel"
                style={{ '--delay': `${index * 80}ms` } as CSSProperties}
              >
                <header>
                  <strong>{group.title}</strong>
                </header>

                <div className="reports-metrics">
                  {group.rows.map(([label, value]) => (
                    <div
                      key={label}
                      className="reports-metric"
                    >
                      <span>{label}</span>
                      <strong>{value}</strong>
                    </div>
                  ))}
                </div>
              </article>
            ))}
          </div>

          <div className="reports-grid reports-grid-three">
            <Breakdown
              title="Sistemas operativos"
              items={data.operatingSystems}
              onOpen={() => navigate(links.devices)}
            />
            <Breakdown
              title="Departamentos"
              items={data.departments}
              onOpen={() => navigate(links.devices)}
            />
            <Breakdown
              title="Tipos de comando"
              items={data.commandTypes}
              onOpen={() => navigate(links.commands)}
            />
          </div>

          <footer className="reports-generated">
            <Cpu size={13} /> Generado:{' '}
            {new Date(data.generatedAtUtc).toLocaleString()}.
            Alcance de datos: Windows y Android; los comandos
            corresponden a los últimos 30 días. PDF y Excel
            contienen el resumen y los desgloses; CSV contiene
            los dispositivos.
          </footer>
        </>
      )}
    </div>
  )
}

function percent(part: number, total: number) {
  return total > 0 ? `${Math.round((part / total) * 100)}%` : '0%'
}

type Tone = 'blue' | 'green' | 'amber' | 'violet' | 'red'

/** Inclinación 3D siguiendo el puntero (se anula con movimiento reducido). */
function tilt(event: MouseEvent<HTMLElement>) {
  const target = event.currentTarget
  const rect = target.getBoundingClientRect()
  const x = (event.clientX - rect.left) / rect.width - 0.5
  const y = (event.clientY - rect.top) / rect.height - 0.5

  target.style.setProperty('--rx', `${(-y * 8).toFixed(2)}deg`)
  target.style.setProperty('--ry', `${(x * 10).toFixed(2)}deg`)
  target.style.setProperty('--mx', `${((x + 0.5) * 100).toFixed(1)}%`)
  target.style.setProperty('--my', `${((y + 0.5) * 100).toFixed(1)}%`)
}

function resetTilt(event: MouseEvent<HTMLElement>) {
  event.currentTarget.style.setProperty('--rx', '0deg')
  event.currentTarget.style.setProperty('--ry', '0deg')
}

function KpiCard({
  icon: Icon,
  label,
  value,
  hint,
  tone,
  onOpen,
  delay,
}: {
  icon: typeof Monitor
  label: string
  value: number
  hint: string
  tone: Tone
  onOpen: () => void
  delay: number
}) {
  const shown = useCountUp(value)

  return (
    <button
      type="button"
      className={`reports-kpi reports-kpi--${tone}`}
      style={{ '--delay': `${delay * 70}ms` } as CSSProperties}
      onMouseMove={tilt}
      onMouseLeave={resetTilt}
      onClick={onOpen}
      aria-label={`${label}: ${value}. Ver detalle`}
    >
      <span className="reports-kpi__glow" aria-hidden="true" />
      <span className="reports-kpi__icon" aria-hidden="true">
        <Icon size={18} />
      </span>
      <span className="reports-kpi__label">{label}</span>
      <strong className="reports-kpi__value">{shown}</strong>
      <span className="reports-kpi__hint">
        {hint}
        <ArrowUpRight size={13} aria-hidden="true" />
      </span>
    </button>
  )
}

function Gauge({
  label,
  value,
  caption,
  tone,
  onOpen,
}: {
  label: string
  value: number
  caption: string
  tone: Tone
  onOpen: () => void
}) {
  const clamped = Math.max(0, Math.min(100, value))
  const shown = useCountUp(clamped)
  const radius = 52
  const circumference = 2 * Math.PI * radius

  return (
    <button
      type="button"
      className={`reports-glass reports-gauge reports-gauge--${tone}`}
      onMouseMove={tilt}
      onMouseLeave={resetTilt}
      onClick={onOpen}
      aria-label={`${label}: ${clamped}%. Ver detalle`}
    >
      <svg viewBox="0 0 128 128" aria-hidden="true">
        <circle className="reports-gauge__track" cx="64" cy="64" r={radius} />
        <circle
          className="reports-gauge__value"
          cx="64"
          cy="64"
          r={radius}
          strokeDasharray={circumference}
          strokeDashoffset={circumference * (1 - shown / 100)}
        />
      </svg>
      <div className="reports-gauge__center">
        <strong>{Math.round(shown)}%</strong>
      </div>
      <div className="reports-gauge__text">
        <span>{label}</span>
        <small>{caption}</small>
      </div>
    </button>
  )
}

function PlatformSplit({
  windows,
  android,
  onOpen,
}: {
  windows: number
  android: number
  onOpen: (platform: 'windows' | 'android') => void
}) {
  const total = Math.max(1, windows + android)
  const windowsShare = (windows / total) * 100

  return (
    <article className="reports-glass reports-split">
      <header>
        <strong>Distribución por plataforma</strong>
      </header>

      <div className="reports-split__bar" aria-hidden="true">
        <span style={{ width: `${windowsShare}%` }} />
      </div>

      <div className="reports-split__legend">
        <button type="button" onClick={() => onOpen('windows')}>
          <Monitor size={14} /> Windows <strong>{windows}</strong>
        </button>
        <button type="button" onClick={() => onOpen('android')}>
          <Smartphone size={14} /> Android <strong>{android}</strong>
        </button>
      </div>
    </article>
  )
}

function Breakdown({
  title,
  items,
  onOpen,
}: {
  title: string
  items: ReportBreakdown[]
  onOpen: () => void
}) {
  const maximum = Math.max(
    1,
    ...items.map(item => item.value),
  )

  return (
    <article className="reports-glass reports-panel">
      <header>
        <strong>{title}</strong>
        <button
          type="button"
          className="reports-link"
          onClick={onOpen}
          aria-label={`Ver detalle de ${title}`}
        >
          Ver <ArrowUpRight size={13} />
        </button>
      </header>

      <div className="reports-breakdown">
        {!items.length ? (
          <p className="reports-empty">Sin datos.</p>
        ) : (
          items.map((item, index) => (
            <div key={item.label}>
              <div>
                <span>{item.label}</span>
                <strong>{item.value}</strong>
              </div>

              <div className="reports-bar">
                <span
                  style={{
                    width:
                      `${(item.value / maximum) * 100}%`,
                    animationDelay: `${index * 60}ms`,
                  }}
                />
              </div>
            </div>
          ))
        )}
      </div>
    </article>
  )
}
