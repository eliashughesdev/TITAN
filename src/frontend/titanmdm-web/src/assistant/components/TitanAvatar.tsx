import { Suspense, lazy, useState } from 'react'

import { supportsWebGL } from '../../components/titan3d/webgl'
import type { TitanAnimationState } from '../context/TitanAssistantContext'
import { TitanAvatarCanvas } from './TitanAvatarCanvas'

// three.js se descarga solo si el equipo puede mostrar a Titan en 3D.
const TitanAvatar3D = lazy(() => import('./TitanAvatar3D'))

interface TitanAvatarProps {
  animation: TitanAnimationState
  variant?: 'full' | 'head'
  followPointer: boolean
  reducedMotion: boolean
  /** Color LED del módulo activo. */
  led: string
}

/**
 * Avatar de Titan en la consola: el mismo robot 3D del login cuando hay
 * WebGL; si no (o si el contexto WebGL se pierde) el avatar SVG.
 */
export function TitanAvatar({
  animation,
  variant = 'full',
  followPointer,
  reducedMotion,
  led,
}: TitanAvatarProps) {
  const [use3D, setUse3D] = useState(supportsWebGL)

  const fallback = (
    <TitanAvatarCanvas
      animation={animation}
      variant={variant}
      followPointer={followPointer}
      reducedMotion={reducedMotion}
    />
  )

  if (!use3D) {
    return fallback
  }

  return (
    <Suspense fallback={fallback}>
      <TitanAvatar3D
        animation={animation}
        variant={variant}
        followPointer={followPointer}
        reducedMotion={reducedMotion}
        led={led}
        onUnavailable={() => setUse3D(false)}
      />
    </Suspense>
  )
}
