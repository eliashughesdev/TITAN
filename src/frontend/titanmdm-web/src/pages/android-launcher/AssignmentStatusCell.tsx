import { TitanStatusBadge } from '../../components/ui'

type Tone = 'danger' | 'success' | 'warning' | 'neutral'

/**
 * Estado de la asignación del launcher y, si falló, el motivo que informó
 * el equipo (antes solo se veía "Failed" sin explicación).
 */
export function AssignmentStatusCell({
  status,
  tone,
  errorMessage,
}: {
  status: string
  tone: Tone
  errorMessage?: string | null
}) {
  return (
    <>
      <TitanStatusBadge label={status} tone={tone} />
      {errorMessage && (
        <small className="launcher-assignment-error" title={errorMessage}>
          {errorMessage}
        </small>
      )}
    </>
  )
}
