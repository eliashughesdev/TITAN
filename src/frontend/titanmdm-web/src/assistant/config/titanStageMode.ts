import type { TitanStageMode } from '../../components/titan3d/titanPoses'
import type { TitanAnimationState } from '../context/TitanAssistantContext'

/** Estado del asistente -> pose del Titan 3D. */
export function stageModeFor(animation: TitanAnimationState): TitanStageMode {
  switch (animation) {
    case 'thinking':
    case 'looking':
      return 'thinking'
    case 'talking':
      return 'talking'
    case 'pointing':
      return 'pointing'
    case 'success':
      return 'success'
    case 'warning':
      return 'warning'
    case 'error':
      return 'error'
    case 'sleeping':
    case 'hiding':
      return 'sleeping'
    default:
      return 'idle'
  }
}
