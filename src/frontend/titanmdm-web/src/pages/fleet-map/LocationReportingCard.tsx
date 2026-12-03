import { useCallback, useEffect, useState } from 'react'
import { MapPin, Save } from 'lucide-react'

import { useAuth } from '../../auth/AuthContext'
import { locationApi } from '../../api/locationApi'

const INTERVALS = [5, 10, 15, 30, 60]

/** Incluye el valor guardado aunque no esté en la lista sugerida. */
const withCurrent = (values: number[], current: number) =>
  [...new Set([...values, current])].sort((a, b) => a - b)

/**
 * Reporte automático de ubicación de la flota Android. Sin esta política
 * el servidor responde "no reportar" y las handhelds (CK65) nunca envían
 * coordenadas: antes no había ninguna pantalla para activarla.
 */
export function LocationReportingCard() {
  const { hasPermission } = useAuth()
  const canManage = hasPermission('android.geofencing.edit')

  const [loaded, setLoaded] = useState(false)
  const [enabled, setEnabled] = useState(false)
  const [interval, setIntervalMinutes] = useState(15)
  const [retention, setRetention] = useState(30)
  const [saving, setSaving] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const load = useCallback(async () => {
    try {
      const policy = await locationApi.getReportingPolicy()
      setEnabled(Boolean(policy.isEnabled))
      if (policy.reportingIntervalMinutes) setIntervalMinutes(policy.reportingIntervalMinutes)
      if (policy.retentionDays) setRetention(policy.retentionDays)
      setError(null)
    } catch {
      setError('No se pudo leer la política de ubicación.')
    } finally {
      setLoaded(true)
    }
  }, [])

  useEffect(() => {
    const id = window.setTimeout(() => void load(), 0)
    return () => window.clearTimeout(id)
  }, [load])

  async function save(nextEnabled = enabled) {
    setSaving(true)
    setMessage(null)
    setError(null)

    try {
      const saved = await locationApi.updateReportingPolicy({
        isEnabled: nextEnabled,
        reportingIntervalMinutes: interval,
        retentionDays: retention,
      })
      setEnabled(Boolean(saved.isEnabled))
      setMessage(
        saved.isEnabled
          ? `Reporte activo cada ${saved.reportingIntervalMinutes} min. Las handhelds lo aplican en su próxima sincronización.`
          : 'Reporte automático desactivado.',
      )
    } catch {
      setError('No se pudo guardar la política de ubicación.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <section
      className={`fleet-location-policy ${enabled ? 'is-on' : 'is-off'}`}
      aria-label="Reporte automático de ubicación"
    >
      <div className="fleet-location-policy__identity">
        <MapPin size={20} />
        <div>
          <strong>Reporte automático de ubicación</strong>
          <span>
            {!loaded
              ? 'Cargando…'
              : enabled
                ? `Activo · cada ${interval} min · historial ${retention} días`
                : 'Desactivado: las handhelds no envían su ubicación.'}
          </span>
        </div>
      </div>

      <div className="fleet-location-policy__controls">
        <label>
          <input
            type="checkbox"
            role="switch"
            aria-label="Activar reporte automático de ubicación"
            checked={enabled}
            disabled={!canManage || saving || !loaded}
            onChange={event => void save(event.target.checked)}
          />
          <span>{enabled ? 'Activado' : 'Desactivado'}</span>
        </label>

        <label>
          <span>Cada</span>
          <select
            aria-label="Intervalo de reporte"
            value={interval}
            disabled={!canManage || saving}
            onChange={event => setIntervalMinutes(Number(event.target.value))}
          >
            {withCurrent(INTERVALS, interval).map(value => (
              <option key={value} value={value}>
                {value} min
              </option>
            ))}
          </select>
        </label>

        <label>
          <span>Historial</span>
          <select
            aria-label="Días de historial"
            value={retention}
            disabled={!canManage || saving}
            onChange={event => setRetention(Number(event.target.value))}
          >
            {withCurrent([7, 30, 90, 180], retention).map(value => (
              <option key={value} value={value}>
                {value} días
              </option>
            ))}
          </select>
        </label>

        <button
          type="button"
          className="fleet-btn"
          disabled={!canManage || saving || !loaded}
          onClick={() => void save()}
        >
          <Save size={15} />
          Guardar
        </button>
      </div>

      {!canManage && (
        <p className="fleet-location-policy__note">
          Tu rol no permite cambiar la política (requiere Geofencing: editar).
        </p>
      )}
      {message && <p className="fleet-location-policy__note" role="status">{message}</p>}
      {error && <p className="fleet-location-policy__note fleet-location-policy__note--error" role="alert">{error}</p>}
    </section>
  )
}
