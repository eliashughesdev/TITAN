import { useEffect, useState } from 'react'
import { useFrame, type RootState } from '@react-three/fiber'
import * as THREE from 'three'

import {
  BASE_POSE,
  CROUCH_POSE,
  FLIGHT_POSE,
  LAUNCH_TIMELINE,
  LED_COLORS,
  NEUTRAL_LED_MODES,
  dampPose,
  easeInOutCubic,
  easeOutBack,
  mixPose,
  poseFor,

  type Pose,
  type TitanStageMode,
} from './titanPoses'

/*
 * Titan humanoide construido por código (sin modelos externos).
 * Altura del modelo ~2.08 unidades, origen en los pies.
 *
 * La jerarquía replica un esqueleto: pelvis -> columna -> pecho ->
 * hombros -> codos -> muñecas, y pelvis -> caderas -> rodillas ->
 * tobillos. Cada frame se calcula una pose objetivo según el estado
 * del login y se amortigua hacia ella (movimiento con inercia), y
 * encima se suman capas procedurales: respiración, levitación,
 * parpadeo, mirada al puntero y gestos.
 */

export const ROBOT_HEIGHT = 2.08

export interface StagePoint {
  /** Centro horizontal en px del canvas. */
  x: number
  /** Línea de los pies en px del canvas. */
  y: number
  /** Altura deseada del robot en px. */
  height: number
}

export interface TitanRobotInput {
  mode: TitanStageMode
  modeSince: number
  emailRatio: number
  showPassword: boolean
  reducedMotion: boolean
  mountedAt: number
  anchor: () => StagePoint | null
  hero: () => StagePoint
  pointer: { x: number; y: number; active: boolean }
  /**
   * Encuadre dentro de un canvas propio (asistente de la consola), en
   * fracciones del alto del canvas: `feet` = línea de los pies y
   * `height` = alto del robot. Si se indica, ignora anchor/hero.
   */
  fit?: { feet: number; height: number; x?: number }
  /** Color LED del módulo activo para los estados neutrales. */
  led?: string
}

function makeRadialTexture(
  inner: string,
  outer: string,
): THREE.Texture {
  const size = 128
  const canvas = document.createElement('canvas')
  canvas.width = size
  canvas.height = size

  const ctx = canvas.getContext('2d')

  if (ctx) {
    const gradient = ctx.createRadialGradient(
      size / 2,
      size / 2,
      0,
      size / 2,
      size / 2,
      size / 2,
    )
    gradient.addColorStop(0, inner)
    gradient.addColorStop(1, outer)
    ctx.fillStyle = gradient
    ctx.fillRect(0, 0, size, size)
  }

  const texture = new THREE.CanvasTexture(canvas)
  texture.colorSpace = THREE.SRGBColorSpace

  return texture
}

function makeShieldShape(): THREE.Shape {
  const shape = new THREE.Shape()
  const w = 0.17
  const top = 0.13
  const shoulder = 0.04
  const bottom = -0.16

  shape.moveTo(-w, top)
  shape.lineTo(w, top)
  shape.lineTo(w, shoulder)
  shape.quadraticCurveTo(w * 0.92, -0.08, 0, bottom)
  shape.quadraticCurveTo(-w * 0.92, -0.08, -w, shoulder)
  shape.lineTo(-w, top)

  return shape
}

function createMaterials() {
  const glowTexture = makeRadialTexture(
    'rgba(255,255,255,1)',
    'rgba(255,255,255,0)',
  )
  const shadowTexture = makeRadialTexture(
    'rgba(6,18,48,0.55)',
    'rgba(6,18,48,0)',
  )

  return {
    cobalt: new THREE.MeshPhysicalMaterial({
      color: '#2453d6',
      metalness: 0.45,
      roughness: 0.3,
      clearcoat: 1,
      clearcoatRoughness: 0.12,
    }),
    cobaltDeep: new THREE.MeshPhysicalMaterial({
      color: '#143a9e',
      metalness: 0.5,
      roughness: 0.34,
      clearcoat: 0.8,
      clearcoatRoughness: 0.2,
    }),
    silver: new THREE.MeshStandardMaterial({
      color: '#e3e9f2',
      metalness: 0.92,
      roughness: 0.2,
    }),
    graphite: new THREE.MeshStandardMaterial({
      color: '#2a3550',
      metalness: 0.75,
      roughness: 0.38,
    }),
    visor: new THREE.MeshPhysicalMaterial({
      color: '#040b1f',
      metalness: 0.3,
      roughness: 0.06,
      clearcoat: 1,
      clearcoatRoughness: 0.03,
    }),
    led: new THREE.MeshBasicMaterial({
      color: '#5cc8ff',
      toneMapped: false,
    }),
    glow: new THREE.SpriteMaterial({
      map: glowTexture,
      color: '#5cc8ff',
      transparent: true,
      blending: THREE.AdditiveBlending,
      depthWrite: false,
      toneMapped: false,
    }),
    flame: new THREE.SpriteMaterial({
      map: glowTexture,
      color: '#7fd6ff',
      transparent: true,
      blending: THREE.AdditiveBlending,
      depthWrite: false,
      toneMapped: false,
    }),
    shadow: new THREE.SpriteMaterial({
      map: shadowTexture,
      transparent: true,
      depthWrite: false,
    }),
    textures: [glowTexture, shadowTexture],
  }
}

type TitanMaterials = ReturnType<typeof createMaterials>

function disposeMaterials(materials: TitanMaterials): void {
  for (const value of Object.values(materials)) {
    if (Array.isArray(value)) {
      value.forEach(texture => texture.dispose())
    } else {
      value.dispose()
    }
  }
}

type RigName =
  | 'root'
  | 'body'
  | 'spine'
  | 'neck'
  | 'head'
  | 'shL'
  | 'shR'
  | 'elL'
  | 'elR'
  | 'wrL'
  | 'wrR'
  | 'fingersL'
  | 'fingersR'
  | 'hipL'
  | 'hipR'
  | 'knL'
  | 'knR'
  | 'ankL'
  | 'ankR'
  | 'eyes'
  | 'eyesOpen'
  | 'eyesSmile'
  | 'flameL'
  | 'flameR'
  | 'flamePackL'
  | 'flamePackR'
  | 'shadow'
  | 'halo'

interface RigContext {
  parts: Partial<Record<RigName, THREE.Object3D>>
  pose: Pose
  blink: { next: number; start: number }
  ledColor: THREE.Color
  tmpColor: THREE.Color
  m: TitanMaterials
  shieldShape: THREE.Shape
  bind: (name: RigName) => (object: THREE.Object3D | null) => void
}

function createRigContext(): RigContext {
  const parts: RigContext['parts'] = {}

  return {
    parts,
    pose: { ...BASE_POSE },
    blink: { next: 2.2, start: -1 },
    ledColor: new THREE.Color('#5cc8ff'),
    tmpColor: new THREE.Color(),
    m: createMaterials(),
    shieldShape: makeShieldShape(),
    bind: name => object => {
      if (object) {
        parts[name] = object
      }
    },
  }
}

/** Un paso de animación: se ejecuta en cada frame, fuera del render. */
function stepTitan(
  ctx: RigContext,
  state: RootState,
  delta: number,
  data: TitanRobotInput | null,
): void {
  const r = ctx.parts
  const m = ctx.m
  const { size, viewport } = state

  if (!data || !r.root || !r.body) {
    return
  }

  const now = performance.now()
  const t = state.clock.elapsedTime
  const elapsed = now - data.modeSince
  const sinceMount = now - data.mountedAt
  const calm = data.reducedMotion ? 0 : 1

  /* ---------- pose objetivo ---------- */

  let target = poseFor(data.mode, {
    showPassword: data.showPassword,
  })
  let lambda = 9

  const booting =
    calm > 0 &&
    sinceMount < 2300 &&
    data.mode === 'idle'

  if (data.mode === 'launch') {
    lambda = 12

    if (elapsed < LAUNCH_TIMELINE.crouchEnd) {
      target = mixPose(target, CROUCH_POSE, 1)
      lambda = 18
    } else if (elapsed < LAUNCH_TIMELINE.flightEnd) {
      target = mixPose(target, FLIGHT_POSE, 1)
    } else {
      target = poseFor('success')
      target.thrust = 0.6
    }
  }

  // Capas procedurales (se suman a la pose objetivo).
  target.rootY += Math.sin(t * 1.7) * 0.025 * calm
  target.spineX += Math.sin(t * 1.15) * 0.014 * calm
  target.shLZ -= Math.sin(t * 1.15) * 0.015 * calm
  target.shRZ += Math.sin(t * 1.15) * 0.015 * calm
  target.thrust += Math.sin(t * 23) * 0.06 * calm

  const follows = data.mode === 'idle' || data.mode === 'talking'

  if (follows && data.pointer.active) {
    target.headY += THREE.MathUtils.clamp(data.pointer.x, -1, 1) * 0.42
    target.headX += THREE.MathUtils.clamp(data.pointer.y, -1, 1) * 0.22
    target.spineY += THREE.MathUtils.clamp(data.pointer.x, -1, 1) * 0.08
  }

  if (booting && sinceMount > 700) {
    // Saludo inicial con la mano derecha de la pantalla.
    target.shRX = -0.2
    target.shRZ = 2.45
    target.elR = -0.5 + Math.sin(t * 11) * 0.38
    target.gripR = 0
    target.headZ = -0.08
    target.eyeSmile = 1
  }

  if (data.mode === 'email') {
    target.headY += (data.emailRatio - 0.5) * 0.7
    target.headZ += (data.emailRatio - 0.5) * -0.12
  }

  if (data.mode === 'authenticating') {
    const sweep = Math.sin(t * 4.2)
    target.headY += sweep * 0.22
    target.wrR += sweep * 0.25
    target.glow = 0.8 + Math.sin(t * 9) * 0.2
  }

  if (data.mode === 'error' && elapsed < 1100) {
    const fade = 1 - elapsed / 1100
    target.headY += Math.sin((elapsed / 1000) * Math.PI * 2 * 3.2) * 0.42 * fade * calm
  }

  if (data.mode === 'success' && elapsed < 900) {
    target.rootY += Math.max(0, Math.sin((elapsed / 900) * Math.PI)) * 0.22 * calm
    target.elR += Math.sin(t * 14) * 0.12 * calm
  }

  if (data.mode === 'launch' && elapsed >= LAUNCH_TIMELINE.flightEnd) {
    target.elR = -0.5 + Math.sin(t * 11) * 0.38 * calm
    target.shRZ = 2.45
    target.shRX = -0.2
    target.gripR = 0
  }

  if (data.mode === 'talking') {
    // Gesticula al hablar y el LED late con la voz.
    target.elR += Math.sin(t * 5.2) * 0.28 * calm
    target.shRZ += Math.sin(t * 2.6) * 0.12 * calm
    target.headX += Math.sin(t * 3.4) * 0.05 * calm
    target.glow = 0.8 + Math.abs(Math.sin(t * 11)) * 0.2
  }

  if (data.mode === 'thinking') {
    target.headZ += Math.sin(t * 1.3) * 0.06 * calm
    target.gripR += Math.sin(t * 6) * 0.15 * calm
    target.glow = 0.7 + Math.sin(t * 4) * 0.15
  }

  if (data.mode === 'pointing') {
    target.shLZ += Math.sin(t * 3) * 0.05 * calm
    target.headY += Math.sin(t * 1.5) * 0.06 * calm
  }

  if (data.mode === 'warning' && elapsed < 900) {
    const fade = 1 - elapsed / 900
    target.wrL += Math.sin(t * 16) * 0.3 * fade * calm
    target.wrR -= Math.sin(t * 16) * 0.3 * fade * calm
  }

  if (data.mode === 'sleeping') {
    // Respiración lenta; el bobbing normal se compensa.
    target.rootY -= Math.sin(t * 1.7) * 0.02 * calm
    target.spineX += Math.sin(t * 0.7) * 0.03 * calm
    target.headX += Math.sin(t * 0.7) * 0.04 * calm
  }

  if (data.mode === 'intro') {
    target.glow = 0.85 + Math.sin(t * 13) * 0.15 * calm
    target.headX += Math.sin(t * 3.1) * 0.04 * calm
    target.wrR += Math.sin(t * 2.4) * 0.1 * calm
  }

  // Parpadeo a intervalos irregulares.
  if (t > ctx.blink.next && ctx.blink.start < 0) {
    ctx.blink.start = t
  }

  if (ctx.blink.start >= 0) {
    const p = (t - ctx.blink.start) / 0.16

    if (p >= 1) {
      ctx.blink.start = -1
      ctx.blink.next = t + 2.4 + Math.random() * 3.2
    } else {
      target.eyeOpen *= Math.abs(Math.cos(p * Math.PI)) * 0.92 + 0.08
    }
  }

  if (calm === 0) {
    lambda = 30
  }

  dampPose(ctx.pose, target, lambda, delta)

  /* ---------- posición y escala en pantalla ---------- */

  const toWorldX = (px: number) => (px / size.width - 0.5) * viewport.width
  const toWorldY = (py: number) => (0.5 - py / size.height) * viewport.height
  const toScale = (pxHeight: number) =>
    (pxHeight * (viewport.height / size.height)) / ROBOT_HEIGHT

  const framed = data.fit
    ? {
        x: size.width * (data.fit.x ?? 0.5),
        y: size.height * data.fit.feet,
        height: size.height * data.fit.height,
      }
    : null
  const anchor = framed ?? data.anchor()
  const hero = data.hero()
  const start = anchor ?? hero

  let px = toWorldX(start.x)
  let py = toWorldY(start.y)
  let scale = toScale(start.height)
  let roll = 0
  let turn = 0
  let lift = 0

  if (!framed && (data.mode === 'launch' || data.mode === 'intro')) {
    const hx = toWorldX(hero.x)
    const hy = toWorldY(hero.y)
    const hs = toScale(hero.height)

    if (data.mode === 'intro' || elapsed >= LAUNCH_TIMELINE.flightEnd) {
      px = hx
      py = hy
      scale = hs

      if (data.mode === 'launch') {
        const settle = (elapsed - LAUNCH_TIMELINE.flightEnd) /
          (LAUNCH_TIMELINE.settleEnd - LAUNCH_TIMELINE.flightEnd)
        lift = (1 - easeOutBack(settle)) * -0.08 * viewport.height
      }
    } else if (elapsed >= LAUNCH_TIMELINE.crouchEnd) {
      const u = (elapsed - LAUNCH_TIMELINE.crouchEnd) /
        (LAUNCH_TIMELINE.flightEnd - LAUNCH_TIMELINE.crouchEnd)
      const k = easeInOutCubic(u)
      const arc = Math.sin(Math.PI * u)
      const dir = Math.sign(hx - px) || 1

      px = px + (hx - px) * k
      py = py + (hy - py) * k + arc * viewport.height * 0.16
      scale = scale + (hs - scale) * k
      roll = -arc * 0.32 * dir
      turn = arc * 0.55 * dir
    }
  }

  r.root.position.set(px, py + lift, 0)

  if (booting) {
    const grow = easeOutBack(sinceMount / 700)
    r.root.scale.setScalar(scale * Math.max(grow, 0.001))
  } else {
    r.root.scale.setScalar(scale)
  }

  /* ---------- aplicar pose al esqueleto ---------- */

  const p = ctx.pose
  const set = (name: RigName, x: number, y: number, z: number) => {
    r[name]?.rotation.set(x, y, z)
  }

  r.body.position.y = p.rootY
  set('body', p.rootRX, p.rootRY + turn, p.rootRZ + roll)
  set('spine', p.spineX, p.spineY, p.spineZ)
  set('neck', p.headX * 0.3, p.headY * 0.3, p.headZ * 0.3)
  set('head', p.headX * 0.7, p.headY * 0.7, p.headZ * 0.7)
  set('shL', p.shLX, p.shLY, p.shLZ)
  set('shR', p.shRX, p.shRY, p.shRZ)
  set('elL', p.elL, 0, 0)
  set('elR', p.elR, 0, 0)
  set('wrL', p.wrL, 0, 0)
  set('wrR', p.wrR, 0, 0)
  set('fingersL', -p.gripL * 1.5, 0, 0)
  set('fingersR', -p.gripR * 1.5, 0, 0)
  set('hipL', p.hipLX, 0, p.hipLZ)
  set('hipR', p.hipRX, 0, p.hipRZ)
  set('knL', p.knL, 0, 0)
  set('knR', p.knR, 0, 0)
  set('ankL', p.ankL, 0, 0)
  set('ankR', p.ankR, 0, 0)

  const open = THREE.MathUtils.clamp(p.eyeOpen, 0.06, 1)
  const smile = p.eyeSmile > 0.5

  if (r.eyesOpen && r.eyesSmile) {
    r.eyesOpen.visible = !smile
    r.eyesSmile.visible = smile
    r.eyesOpen.scale.set(1, open, 1)
  }

  if (r.eyes) {
    const look = data.mode === 'email' ? (data.emailRatio - 0.5) * 0.06 : 0
    r.eyes.position.x = look
  }

  // Color de los LED según el estado, con transición suave.
  ctx.tmpColor.set(
    data.led && NEUTRAL_LED_MODES.has(data.mode)
      ? data.led
      : LED_COLORS[data.mode],
  )
  ctx.ledColor.lerp(ctx.tmpColor, 1 - Math.exp(-6 * delta))
  m.led.color.copy(ctx.ledColor).multiplyScalar(0.45 + p.glow * 0.75)
  m.glow.color.copy(ctx.ledColor)
  m.glow.opacity = 0.25 + p.glow * 0.45

  const thrust = THREE.MathUtils.clamp(p.thrust, 0, 1.2)
  m.flame.opacity = 0.2 + thrust * 0.7

  for (const name of ['flameL', 'flameR'] as const) {
    r[name]?.scale.set(0.16 + thrust * 0.12, 0.2 + thrust * 0.55, 1)
  }

  for (const name of ['flamePackL', 'flamePackR'] as const) {
    r[name]?.scale.set(0.12 + thrust * 0.1, 0.14 + thrust * 0.42, 1)
  }

  if (r.shadow) {
    const airborne = data.mode === 'launch' && elapsed > LAUNCH_TIMELINE.crouchEnd
    const sm = r.shadow as THREE.Sprite
    const offFrame = framed !== null && framed.y > size.height
    const target = airborne || offFrame || data.mode === 'intro' ? 0 : 1 - THREE.MathUtils.clamp(p.rootY * 2, 0, 0.6)
    sm.material.opacity += (target - sm.material.opacity) * (1 - Math.exp(-10 * delta))
  }

  if (r.halo) {
    r.halo.scale.setScalar(0.55 + p.glow * 0.25)
  }
}

export function TitanRobot3D({
  input,
}: {
  input: TitanRobotInput
}) {
  const [ctx] = useState(createRigContext)

  useEffect(() => () => disposeMaterials(ctx.m), [ctx])

  useFrame((state, delta) => stepTitan(ctx, state, delta, input))

  const M = ctx.m
  const reg = ctx.bind
  const shieldShape = ctx.shieldShape

  // Helpers de geometría para brazos y piernas simétricos.
  const arm = (side: 'L' | 'R') => {
    const dir = side === 'L' ? -1 : 1

    return (
      <group ref={reg(side === 'L' ? 'shL' : 'shR')} position={[0.4 * dir, 0.16, 0]}>
        <mesh material={M.graphite}>
          <sphereGeometry args={[0.1, 24, 16]} />
        </mesh>
        <mesh material={M.cobalt} position={[0.015 * dir, -0.025, 0]} rotation={[0, 0, -0.3 * dir]} scale={[1.12, 0.78, 1.08]}>
          <sphereGeometry args={[0.155, 28, 16, 0, Math.PI * 2, 0, Math.PI / 1.7]} />
        </mesh>
        <mesh material={M.silver} position={[0.13 * dir, 0.02, 0]} rotation={[0, 0, Math.PI / 2]}>
          <cylinderGeometry args={[0.035, 0.035, 0.02, 20]} />
        </mesh>
        <mesh material={M.cobalt} position={[0, -0.18, 0]}>
          <capsuleGeometry args={[0.082, 0.19, 8, 20]} />
        </mesh>
        <group ref={reg(side === 'L' ? 'elL' : 'elR')} position={[0, -0.36, 0]}>
          <mesh material={M.graphite}>
            <sphereGeometry args={[0.068, 20, 14]} />
          </mesh>
          <mesh material={M.silver} position={[0, -0.16, 0]}>
            <capsuleGeometry args={[0.084, 0.17, 8, 20]} />
          </mesh>
          <mesh material={M.led} position={[0, -0.16, 0.082]}>
            <boxGeometry args={[0.022, 0.15, 0.012]} />
          </mesh>
          <mesh material={M.cobaltDeep} position={[0, -0.27, 0]}>
            <cylinderGeometry args={[0.092, 0.08, 0.05, 20]} />
          </mesh>
          <group ref={reg(side === 'L' ? 'wrL' : 'wrR')} position={[0, -0.33, 0]} scale={1.22}>
            <mesh material={M.graphite} position={[0, -0.05, 0]}>
              <boxGeometry args={[0.1, 0.1, 0.05]} />
            </mesh>
            <group ref={reg(side === 'L' ? 'fingersL' : 'fingersR')} position={[0, -0.1, 0.005]}>
              {[-0.036, -0.012, 0.012, 0.036].map(x => (
                <mesh key={x} material={M.silver} position={[x, -0.035, 0]}>
                  <capsuleGeometry args={[0.013, 0.045, 4, 10]} />
                </mesh>
              ))}
            </group>
            <mesh material={M.silver} position={[-0.06 * dir, -0.05, 0.02]} rotation={[0.3, 0, 0.6 * dir]}>
              <capsuleGeometry args={[0.015, 0.045, 4, 10]} />
            </mesh>
          </group>
        </group>
      </group>
    )
  }

  const leg = (side: 'L' | 'R') => {
    const dir = side === 'L' ? -1 : 1
    const flameName = side === 'L' ? 'flameL' : 'flameR'

    return (
      <group ref={reg(side === 'L' ? 'hipL' : 'hipR')} position={[0.14 * dir, -0.04, 0]}>
        <mesh material={M.graphite}>
          <sphereGeometry args={[0.085, 20, 14]} />
        </mesh>
        <mesh material={M.cobaltDeep} position={[0, -0.2, 0]}>
          <capsuleGeometry args={[0.108, 0.19, 8, 20]} />
        </mesh>
        <group ref={reg(side === 'L' ? 'knL' : 'knR')} position={[0, -0.4, 0]}>
          <mesh material={M.silver}>
            <sphereGeometry args={[0.08, 20, 14]} />
          </mesh>
          <mesh material={M.cobalt} position={[0, 0.0, 0.06]} scale={[1, 1, 0.6]}>
            <sphereGeometry args={[0.07, 18, 12]} />
          </mesh>
          <mesh material={M.cobalt} position={[0, -0.21, 0]}>
            <capsuleGeometry args={[0.098, 0.2, 8, 20]} />
          </mesh>
          <mesh material={M.led} position={[0.0, -0.21, 0.096]}>
            <boxGeometry args={[0.022, 0.16, 0.012]} />
          </mesh>
          <group ref={reg(side === 'L' ? 'ankL' : 'ankR')} position={[0, -0.42, 0]}>
            <mesh material={M.graphite}>
              <sphereGeometry args={[0.06, 16, 12]} />
            </mesh>
            <mesh material={M.silver} position={[0, -0.06, 0.04]}>
              <boxGeometry args={[0.17, 0.09, 0.28]} />
            </mesh>
            <mesh material={M.cobaltDeep} position={[0, -0.03, 0.17]} rotation={[Math.PI / 2, 0, 0]}>
              <cylinderGeometry args={[0.085, 0.085, 0.05, 20, 1, false, 0, Math.PI]} />
            </mesh>
            <sprite ref={reg(flameName)} material={M.flame} position={[0, -0.16, 0.02]} center={[0.5, 0.85]} />
          </group>
        </group>
      </group>
    )
  }

  return (
    <group ref={reg('root')}>
      <sprite ref={reg('shadow')} material={M.shadow} position={[0, 0.01, -0.2]} scale={[1.05, 0.16, 1]} />

      <group ref={reg('body')}>
        {/* Pelvis */}
        <group position={[0, 0.98, 0]}>
          <mesh material={M.cobaltDeep} scale={[1.1, 0.7, 0.82]}>
            <sphereGeometry args={[0.2, 28, 18]} />
          </mesh>
          <mesh material={M.silver} position={[0, 0.06, 0]} rotation={[Math.PI / 2, 0, 0]} scale={[1.08, 0.8, 1]}>
            <torusGeometry args={[0.19, 0.022, 10, 36]} />
          </mesh>
          <mesh material={M.led} position={[0, 0.06, 0.168]}>
            <boxGeometry args={[0.07, 0.022, 0.012]} />
          </mesh>

          {leg('L')}
          {leg('R')}

          {/* Columna y torso */}
          <group ref={reg('spine')} position={[0, 0.08, 0]}>
            {[0.03, 0.09, 0.15].map((y, i) => (
              <mesh key={y} material={i === 1 ? M.silver : M.graphite} position={[0, y, 0]}>
                <cylinderGeometry args={[0.17 - i * 0.005, 0.175, 0.055, 28]} />
              </mesh>
            ))}

            <group position={[0, 0.26, 0]}>
              <mesh material={M.cobalt} scale={[1.18, 0.86, 0.74]}>
                <sphereGeometry args={[0.3, 36, 24]} />
              </mesh>
              <mesh material={M.cobaltDeep} position={[0, -0.12, 0]} scale={[1.05, 0.6, 0.7]}>
                <sphereGeometry args={[0.24, 28, 16]} />
              </mesh>

              {/* Placa pectoral con escudo y núcleo LED */}
              <mesh material={M.silver} position={[0, 0.02, 0.17]} rotation={[-0.12, 0, 0]}>
                <extrudeGeometry args={[shieldShape, { depth: 0.035, bevelEnabled: true, bevelSize: 0.014, bevelThickness: 0.014, bevelSegments: 3, curveSegments: 18 }]} />
              </mesh>
              <mesh material={M.cobaltDeep} position={[0, 0.005, 0.222]} rotation={[Math.PI / 2 - 0.12, 0, 0]}>
                <cylinderGeometry args={[0.07, 0.07, 0.02, 6]} />
              </mesh>
              <mesh material={M.led} position={[0, 0.005, 0.234]} rotation={[Math.PI / 2 - 0.12, 0, 0]}>
                <cylinderGeometry args={[0.045, 0.045, 0.012, 6]} />
              </mesh>
              <sprite ref={reg('halo')} material={M.glow} position={[0, 0.005, 0.26]} />

              {/* Mochila con propulsores */}
              <group position={[0, 0.0, -0.21]}>
                <mesh material={M.graphite} scale={[1, 1, 0.55]}>
                  <capsuleGeometry args={[0.13, 0.16, 8, 20]} />
                </mesh>
                {[-0.08, 0.08].map(x => (
                  <group key={x} position={[x, -0.18, -0.02]}>
                    <mesh material={M.silver}>
                      <cylinderGeometry args={[0.04, 0.055, 0.08, 18, 1, true]} />
                    </mesh>
                    <sprite
                      ref={reg(x < 0 ? 'flamePackL' : 'flamePackR')}
                      material={M.flame}
                      position={[0, -0.06, 0]}
                      center={[0.5, 0.85]}
                    />
                  </group>
                ))}
              </group>

              {arm('L')}
              {arm('R')}

              {/* Cuello y cabeza */}
              <group ref={reg('neck')} position={[0, 0.24, 0]}>
                <mesh material={M.graphite} position={[0, 0.04, 0]}>
                  <cylinderGeometry args={[0.07, 0.085, 0.1, 20]} />
                </mesh>
                <mesh material={M.silver} position={[0, 0.02, 0]}>
                  <torusGeometry args={[0.085, 0.012, 8, 24]} />
                </mesh>

                <group ref={reg('head')} position={[0, 0.22, 0]}>
                  <mesh material={M.cobalt} scale={[1, 1.08, 1.02]}>
                    <sphereGeometry args={[0.25, 40, 28]} />
                  </mesh>
                  <mesh material={M.visor} scale={[1.02, 1.1, 1.05]}>
                    <sphereGeometry args={[0.25, 40, 24, Math.PI / 2 - 0.95, 1.9, 1.02, 0.8]} />
                  </mesh>
                  <mesh material={M.cobaltDeep} position={[0, 0.25, -0.03]} scale={[1, 1, 1]}>
                    <boxGeometry args={[0.05, 0.06, 0.3]} />
                  </mesh>
                  <mesh material={M.graphite} position={[0, -0.19, 0.13]} rotation={[0.5, 0, 0]} scale={[1.5, 0.5, 1]}>
                    <sphereGeometry args={[0.07, 20, 12]} />
                  </mesh>

                  {/* Módulos laterales tipo audífono */}
                  {[-1, 1].map(dir => (
                    <group key={dir} position={[0.25 * dir, 0.0, 0]} rotation={[0, 0, Math.PI / 2]}>
                      <mesh material={M.silver}>
                        <cylinderGeometry args={[0.075, 0.075, 0.06, 28]} />
                      </mesh>
                      <mesh material={M.led} position={[0, 0.032 * -dir, 0]} rotation={[Math.PI / 2, 0, 0]}>
                        <torusGeometry args={[0.045, 0.009, 8, 28]} />
                      </mesh>
                      <mesh material={M.silver} position={[0, 0.03 * -dir, 0]} rotation={[0, 0, 0]}>
                        <cylinderGeometry args={[0.008, 0.008, 0.1, 8]} />
                      </mesh>
                    </group>
                  ))}

                  {/* Ojos LED */}
                  <group ref={reg('eyes')} position={[0, 0.02, 0.262]}>
                    <group ref={reg('eyesOpen')}>
                      {[-0.085, 0.085].map(x => (
                        <mesh key={x} material={M.led} position={[x, 0, 0]} rotation={[0, x * 1.6, Math.PI / 2]}>
                          <capsuleGeometry args={[0.032, 0.05, 6, 14]} />
                        </mesh>
                      ))}
                    </group>
                    <group ref={reg('eyesSmile')} visible={false}>
                      {[-0.085, 0.085].map(x => (
                        <mesh key={x} material={M.led} position={[x, -0.015, 0]} rotation={[0, x * 1.6, 0]}>
                          <torusGeometry args={[0.04, 0.012, 8, 20, Math.PI]} />
                        </mesh>
                      ))}
                    </group>
                  </group>
                </group>
              </group>
            </group>
          </group>
        </group>
      </group>
    </group>
  )
}

