import {
  Component,
  useEffect,
  useState,
  type ReactNode,
  type RefObject,
} from 'react'
import { Canvas, useThree } from '@react-three/fiber'
import * as THREE from 'three'
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js'

import { TitanRobot3D, type TitanRobotInput } from './TitanRobot3D'
import { heroPoint } from './stageLayout'
import type { TitanStageMode } from './titanPoses'

import './TitanLoginStage.css'

/*
 * Escenario WebGL del login. Ocupa toda la ventana con un canvas
 * transparente que no captura el puntero: el formulario sigue siendo
 * 100 % usable debajo. El robot se posiciona sobre el elemento
 * `anchorRef` (encima de la tarjeta) y, al autenticar, vuela hacia
 * el punto "hero" donde se presenta junto a Fiorella.
 */

export interface TitanLoginStageProps {
  mode: TitanStageMode
  emailLength: number
  showPassword: boolean
  reducedMotion: boolean
  anchorRef: RefObject<HTMLElement | null>
  /** Se llama si WebGL falla para volver al robot CSS. */
  onUnavailable: () => void
}

/** Reflejos de estudio para el metal (sin archivos HDR externos). */
function applyStudioEnvironment(
  gl: THREE.WebGLRenderer,
  scene: THREE.Scene,
): () => void {
  const pmrem = new THREE.PMREMGenerator(gl)
  const room = new RoomEnvironment()
  const texture = pmrem.fromScene(room, 0.04).texture

  scene.environment = texture

  return () => {
    scene.environment = null
    texture.dispose()
    room.dispose()
    pmrem.dispose()
  }
}

function SceneEnvironment() {
  const gl = useThree(state => state.gl)
  const scene = useThree(state => state.scene)

  useEffect(() => applyStudioEnvironment(gl, scene), [gl, scene])

  return null
}

class StageErrorBoundary extends Component<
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

interface StageSync {
  mode: TitanStageMode
  emailLength: number
  showPassword: boolean
  reducedMotion: boolean
}

function createInput(
  anchorRef: RefObject<HTMLElement | null>,
  initial: StageSync,
): TitanRobotInput {
  const now = performance.now()
  const input: TitanRobotInput = {
    mode: initial.mode,
    modeSince: now,
    emailRatio: 0,
    showPassword: initial.showPassword,
    reducedMotion: initial.reducedMotion,
    mountedAt: now,
    pointer: { x: 0, y: 0, active: false },
    anchor: () => {
      const element = anchorRef.current

      if (!element) {
        return null
      }

      const rect = element.getBoundingClientRect()

      if (rect.width === 0 && rect.height === 0) {
        return null
      }

      return {
        x: rect.left + rect.width / 2,
        y: rect.bottom,
        height: rect.height,
      }
    },
    hero: () => heroPoint(window.innerWidth, window.innerHeight),
  }

  syncInput(input, initial)

  return input
}

/** Pasa las props al estado que lee el bucle de render. */
function syncInput(input: TitanRobotInput, next: StageSync): void {
  if (input.mode !== next.mode) {
    input.mode = next.mode
    input.modeSince = performance.now()
  }

  // La mirada recorre el campo de correo a medida que se escribe.
  input.emailRatio = Math.min(next.emailLength / 28, 1)
  input.showPassword = next.showPassword
  input.reducedMotion = next.reducedMotion
}

/** Conecta el puntero a la mirada del robot; devuelve la limpieza. */
function trackPointer(input: TitanRobotInput): () => void {
  const onMove = (event: PointerEvent) => {
    const anchor = input.anchor()

    if (!anchor) {
      return
    }

    const headY = anchor.y - anchor.height * 0.85

    input.pointer.x = (event.clientX - anchor.x) / (window.innerWidth * 0.35)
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
  }
}

export default function TitanLoginStage({
  mode,
  emailLength,
  showPassword,
  reducedMotion,
  anchorRef,
  onUnavailable,
}: TitanLoginStageProps) {
  const [input] = useState(() =>
    createInput(anchorRef, { mode, emailLength, showPassword, reducedMotion }),
  )

  // Sin re-renderizar la escena en cada tecla.
  useEffect(() => {
    syncInput(input, { mode, emailLength, showPassword, reducedMotion })
  }, [input, mode, emailLength, showPassword, reducedMotion])

  useEffect(() => trackPointer(input), [input])

  return (
    <div className="titan-stage" aria-hidden="true">
      <StageErrorBoundary onError={onUnavailable}>
        <Canvas
          dpr={[1, 2]}
          gl={{
            alpha: true,
            antialias: true,
            powerPreference: 'high-performance',
          }}
          camera={{ fov: 24, position: [0, 0, 16], near: 0.1, far: 60 }}
          onCreated={({ gl }) => {
            gl.setClearColor(0x000000, 0)
            gl.domElement.addEventListener('webglcontextlost', onUnavailable)
          }}
        >
          <SceneEnvironment />
          <hemisphereLight args={['#dfe8ff', '#0b1a44', 0.7]} />
          <directionalLight position={[-4, 6, 8]} intensity={2.1} color="#ffffff" />
          <directionalLight position={[5, 2, -6]} intensity={2.4} color="#6f9bff" />
          <pointLight position={[0, -3, 6]} intensity={6} distance={20} color="#5cc8ff" />
          <TitanRobot3D input={input} />
        </Canvas>
      </StageErrorBoundary>
    </div>
  )
}
