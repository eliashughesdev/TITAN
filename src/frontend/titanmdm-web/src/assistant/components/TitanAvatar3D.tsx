import {
  Component,
  useEffect,
  useRef,
  useState,
  type ReactNode,
} from 'react'
import { Canvas } from '@react-three/fiber'

import {
  TitanRobot3D,
  type TitanRobotInput,
} from '../../components/titan3d/TitanRobot3D'
import { TitanSceneLighting } from '../../components/titan3d/TitanSceneLighting'
import type { TitanStageMode } from '../../components/titan3d/titanPoses'
import type { TitanAnimationState } from '../context/TitanAssistantContext'
import { stageModeFor } from '../config/titanStageMode'

/*
 * Titan 3D dentro de la consola: el mismo modelo del login, encuadrado
 * en el dock (cuerpo completo) o en la burbuja minimizada (solo cabeza).
 * Se carga en diferido; TitanAvatar decide si usarlo o el avatar SVG.
 */

export interface TitanAvatar3DProps {
  animation: TitanAnimationState
  variant: 'full' | 'head'
  followPointer: boolean
  reducedMotion: boolean
  /** Color LED del módulo activo (theme.led). */
  led: string
  onUnavailable: () => void
}

/*
 * Encuadres, en fracciones del canvas. El canvas del dock es mayor que
 * el botón (ver .titan-avatar-3d--full) para que los brazos no se corten
 * al señalar; x apunta al centro del botón dentro de ese canvas.
 */
const FITS = {
  full: { x: 0.611, feet: 0.975, height: 0.76 },
  head: { x: 0.5, feet: 2.5, height: 2.45 },
} as const

interface AvatarSync {
  mode: TitanStageMode
  reducedMotion: boolean
  led: string
}

function createInput(
  variant: 'full' | 'head',
  initial: AvatarSync,
): TitanRobotInput {
  const now = performance.now()

  return {
    mode: initial.mode,
    modeSince: now,
    emailRatio: 0,
    showPassword: false,
    reducedMotion: initial.reducedMotion,
    mountedAt: now,
    pointer: { x: 0, y: 0, active: false },
    fit: FITS[variant],
    led: initial.led,
    anchor: () => null,
    hero: () => ({ x: 0, y: 0, height: 1 }),
  }
}

function syncInput(input: TitanRobotInput, next: AvatarSync): void {
  if (input.mode !== next.mode) {
    input.mode = next.mode
    input.modeSince = performance.now()
  }

  input.reducedMotion = next.reducedMotion
  input.led = next.led
}

/** La mirada sigue al puntero respecto de la cabeza de Titan. */
function trackPointer(
  input: TitanRobotInput,
  element: HTMLElement,
): () => void {
  const onMove = (event: PointerEvent) => {
    const rect = element.getBoundingClientRect()
    const fit = input.fit ?? FITS.full
    const headX = rect.left + rect.width * (fit.x ?? 0.5)
    const headY =
      rect.top +
      rect.height * (fit.feet - fit.height * 0.86)

    input.pointer.x = (event.clientX - headX) / (window.innerWidth * 0.35)
    input.pointer.y = (event.clientY - headY) / (window.innerHeight * 0.45)
    input.pointer.active = true
  }

  const onLeave = () => {
    input.pointer.active = false
  }

  window.addEventListener('pointermove', onMove, { passive: true })
  document.addEventListener('pointerleave', onLeave)

  return () => {
    window.removeEventListener('pointermove', onMove)
    document.removeEventListener('pointerleave', onLeave)
    input.pointer.active = false
  }
}

class AvatarErrorBoundary extends Component<
  { onError: () => void; children: ReactNode },
  { failed: boolean }
> {
  state = { failed: false }

  static getDerivedStateFromError() {
    return { failed: true }
  }

  componentDidCatch() {
    this.props.onError()
  }

  render() {
    return this.state.failed ? null : this.props.children
  }
}

export default function TitanAvatar3D({
  animation,
  variant,
  followPointer,
  reducedMotion,
  led,
  onUnavailable,
}: TitanAvatar3DProps) {
  const mode = stageModeFor(animation)
  const wrapperRef = useRef<HTMLDivElement>(null)
  const [input] = useState(() =>
    createInput(variant, { mode, reducedMotion, led }),
  )

  useEffect(() => {
    syncInput(input, { mode, reducedMotion, led })
  }, [input, mode, reducedMotion, led])

  useEffect(() => {
    const element = wrapperRef.current

    if (!followPointer || !element) {
      return
    }

    return trackPointer(input, element)
  }, [input, followPointer])

  return (
    <div
      ref={wrapperRef}
      className={`titan-avatar-3d titan-avatar-3d--${variant}`}
      aria-hidden="true"
    >
      <AvatarErrorBoundary onError={onUnavailable}>
        <Canvas
          dpr={[1, 2]}
          gl={{ alpha: true, antialias: true }}
          camera={{ fov: 24, position: [0, 0, 16], near: 0.1, far: 60 }}
          onCreated={({ gl }) => {
            gl.setClearColor(0x000000, 0)
            gl.domElement.addEventListener('webglcontextlost', onUnavailable)
          }}
        >
          <TitanSceneLighting />
          <TitanRobot3D input={input} />
        </Canvas>
      </AvatarErrorBoundary>
    </div>
  )
}
