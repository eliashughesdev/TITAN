/*
 * Poses del Titan 3D del login.
 *
 * Todas las rotaciones están en radianes y siguen estas convenciones
 * (el robot mira hacia la cámara, +Z):
 *  - "L" es el brazo/pierna que aparece a la IZQUIERDA de la pantalla.
 *  - Hombro X negativo: el brazo sube hacia adelante.
 *  - Hombro Z: positivo mueve la mano hacia +X (derecha de pantalla).
 *    Para L eso es "hacia adentro", para R es "hacia afuera".
 *  - Codo negativo: el antebrazo se dobla hacia adelante/arriba.
 *  - Cabeza X positiva: mira hacia abajo. Cabeza Y positiva: gira
 *    hacia la derecha de la pantalla.
 *  - Cadera X negativa: el muslo sube hacia adelante; rodilla positiva
 *    dobla la pierna hacia atrás.
 *
 * Este módulo no depende de three.js para poder probarse en jsdom.
 */

export const JOINTS = [
  'rootY',
  'rootRX',
  'rootRY',
  'rootRZ',
  'spineX',
  'spineY',
  'spineZ',
  'headX',
  'headY',
  'headZ',
  'shLX',
  'shLY',
  'shLZ',
  'elL',
  'wrL',
  'shRX',
  'shRY',
  'shRZ',
  'elR',
  'wrR',
  'hipLX',
  'hipLZ',
  'knL',
  'ankL',
  'hipRX',
  'hipRZ',
  'knR',
  'ankR',
  'gripL',
  'gripR',
  'eyeOpen',
  'eyeSmile',
  'glow',
  'thrust',
] as const

export type Joint = (typeof JOINTS)[number]

export type Pose = Record<Joint, number>

export type TitanStageMode =
  | 'idle'
  | 'email'
  | 'password'
  | 'authenticating'
  | 'error'
  | 'success'
  | 'launch'
  | 'intro'
  // Estados del asistente dentro de la consola.
  | 'thinking'
  | 'talking'
  | 'warning'
  | 'pointing'
  | 'sleeping'

export const BASE_POSE: Pose = {
  rootY: 0.05,
  rootRX: 0,
  rootRY: 0,
  rootRZ: 0,
  spineX: 0,
  spineY: 0,
  spineZ: 0,
  headX: 0,
  headY: 0,
  headZ: 0,
  shLX: 0.06,
  shLY: 0,
  shLZ: -0.14,
  elL: -0.28,
  wrL: 0,
  shRX: 0.06,
  shRY: 0,
  shRZ: 0.14,
  elR: -0.28,
  wrR: 0,
  hipLX: 0,
  hipLZ: -0.04,
  knL: 0.06,
  ankL: 0,
  hipRX: 0,
  hipRZ: 0.04,
  knR: 0.06,
  ankR: 0,
  gripL: 0.35,
  gripR: 0.35,
  eyeOpen: 1,
  eyeSmile: 0,
  glow: 0.75,
  thrust: 0.25,
}

/** Cubrir el visor con ambas manos (protocolo de privacidad). */
const COVER_EYES: Partial<Pose> = {
  // Resuelto por cinemática: codos al frente a la altura del hombro,
  // palmas frente al visor (lado L = espejo de R).
  headX: 0.1,
  spineX: 0.06,
  shLX: -1.744,
  shLY: 0.684,
  shLZ: 0.092,
  elL: -1.428,
  wrL: 0.25,
  shRX: -1.744,
  shRY: -0.684,
  shRZ: -0.092,
  elR: -1.428,
  wrR: 0.25,
  gripL: 0.08,
  gripR: 0.08,
  glow: 0.35,
}

export const MODE_POSES: Record<TitanStageMode, Partial<Pose>> = {
  idle: {},
  email: {
    headX: 0.34,
    spineX: 0.1,
    shRX: -0.5,
    shRZ: -0.2,
    elR: -1.5,
    gripR: 0.6,
    glow: 0.9,
  },
  password: COVER_EYES,
  authenticating: {
    headX: 0.42,
    spineX: 0.16,
    shRX: -1.25,
    shRZ: -0.05,
    elR: -0.25,
    wrR: -0.5,
    gripR: 0,
    shLX: 0.1,
    elL: -0.9,
    glow: 1,
  },
  error: {
    headX: 0.08,
    shLX: -0.35,
    shLZ: -0.65,
    elL: -1.6,
    shRX: -0.35,
    shRZ: 0.65,
    elR: -1.6,
    gripL: 0,
    gripR: 0,
    glow: 0.85,
  },
  success: {
    headX: -0.12,
    spineX: -0.06,
    shRX: -0.25,
    shRZ: 2.55,
    elR: -0.55,
    gripR: 1,
    shLZ: -0.3,
    eyeSmile: 1,
    glow: 1,
    thrust: 0.6,
  },
  launch: {
    headX: -0.18,
    spineX: 0.22,
    shLX: 0.4,
    shLZ: -0.5,
    elL: -0.4,
    shRX: 0.4,
    shRZ: 0.5,
    elR: -0.4,
    hipLX: -0.25,
    hipRX: -0.25,
    knL: 0.55,
    knR: 0.55,
    ankL: 0.3,
    ankR: 0.3,
    gripL: 1,
    gripR: 1,
    eyeSmile: 1,
    glow: 1,
    thrust: 1,
  },
  intro: {
    headY: 0.18,
    spineY: 0.1,
    shRX: -0.55,
    shRZ: 0.95,
    elR: -0.55,
    wrR: 0,
    gripR: 0.15,
    eyeSmile: 0,
    glow: 1,
    thrust: 0.45,
  },
  thinking: {
    // Mano al mentón (resuelto por cinemática) y mirada hacia arriba.
    headX: -0.18,
    headZ: 0.14,
    shRX: -1.223,
    shRY: -1.058,
    shRZ: 0.036,
    elR: -1.854,
    wrR: 0.2,
    gripR: 0.75,
    shLX: -0.25,
    shLZ: 0.45,
    elL: -1.45,
    gripL: 0.6,
    glow: 0.85,
  },
  talking: {
    headX: -0.04,
    shRX: -0.65,
    shRZ: 0.3,
    elR: -1.15,
    wrR: -0.2,
    gripR: 0,
    shLX: -0.25,
    shLZ: -0.2,
    elL: -0.7,
    gripL: 0.2,
    glow: 1,
  },
  warning: {
    // Palmas al frente: "cuidado".
    headX: 0.06,
    shLX: -1.05,
    shLZ: -0.3,
    elL: -1.35,
    wrL: -0.6,
    shRX: -1.05,
    shRZ: 0.3,
    elR: -1.35,
    wrR: -0.6,
    gripL: 0,
    gripR: 0,
    glow: 0.95,
  },
  pointing: {
    // Señala hacia el contenido (izquierda de la pantalla).
    headY: -0.38,
    spineY: -0.12,
    shLX: -0.3,
    shLZ: -1.45,
    elL: -0.08,
    gripL: 0.7,
    shRX: 0.05,
    shRZ: 0.2,
    glow: 1,
  },
  sleeping: {
    rootY: 0.0,
    headX: 0.42,
    headZ: 0.1,
    spineX: 0.14,
    shLZ: -0.06,
    shRZ: 0.06,
    elL: -0.15,
    elR: -0.15,
    eyeOpen: 0.06,
    glow: 0.18,
    thrust: 0.08,
  },
}

/** Estados en los que el LED toma el color del módulo activo. */
export const NEUTRAL_LED_MODES: ReadonlySet<TitanStageMode> = new Set([
  'idle',
  'email',
  'password',
  'launch',
  'intro',
  'thinking',
  'talking',
  'pointing',
  'sleeping',
])

/** Pose agachada que prepara el salto hacia el centro. */
export const CROUCH_POSE: Partial<Pose> = {
  rootY: -0.12,
  spineX: 0.35,
  headX: -0.2,
  shLX: 0.85,
  shLZ: -0.25,
  elL: -0.5,
  shRX: 0.85,
  shRZ: 0.25,
  elR: -0.5,
  hipLX: -0.95,
  hipRX: -0.95,
  knL: 1.6,
  knR: 1.6,
  ankL: -0.55,
  ankR: -0.55,
  gripL: 1,
  gripR: 1,
  thrust: 0.6,
}

/** Pose aérea: brazos adelante, piernas recogidas y propulsores a full. */
export const FLIGHT_POSE: Partial<Pose> = {
  spineX: 0.28,
  headX: -0.28,
  shLX: -2.6,
  shLZ: 0.15,
  elL: -0.15,
  shRX: -2.6,
  shRZ: -0.15,
  elR: -0.15,
  hipLX: -0.55,
  hipRX: -0.2,
  knL: 1.1,
  knR: 0.45,
  ankL: 0.5,
  ankR: 0.5,
  gripL: 1,
  gripR: 1,
  eyeSmile: 1,
  glow: 1,
  thrust: 1,
}

export function poseFor(
  mode: TitanStageMode,
  options: { showPassword?: boolean } = {},
): Pose {
  const pose: Pose = { ...BASE_POSE, ...MODE_POSES[mode] }

  // "Mostrar contraseña": baja la mano izquierda y gira la cabeza para
  // no mirar la clave. Nunca usa el contenido de la contraseña.
  if (mode === 'password' && options.showPassword) {
    pose.shRX = BASE_POSE.shRX
    pose.shRY = 0
    pose.shRZ = BASE_POSE.shRZ + 0.2
    pose.elR = -0.5
    pose.gripR = 0.4
    pose.headY = -0.75
    pose.headX = 0.05
    pose.glow = 0.55
  }

  return pose
}

export function mixPose(
  a: Pose,
  b: Partial<Pose>,
  t: number,
): Pose {
  const out = { ...a }
  const k = Math.min(Math.max(t, 0), 1)

  for (const key of Object.keys(b) as Joint[]) {
    const target = b[key]

    if (target !== undefined) {
      out[key] = a[key] + (target - a[key]) * k
    }
  }

  return out
}

/**
 * Amortiguación exponencial independiente del framerate: mueve
 * `current` hacia `target` in situ. `lambda` mayor = más rápido.
 */
export function dampPose(
  current: Pose,
  target: Pose,
  lambda: number,
  dt: number,
): void {
  const k = 1 - Math.exp(-lambda * Math.min(dt, 0.1))

  for (const key of JOINTS) {
    current[key] += (target[key] - current[key]) * k
  }
}

export const LED_COLORS: Record<TitanStageMode, string> = {
  idle: '#5cc8ff',
  email: '#5cc8ff',
  password: '#5cc8ff',
  authenticating: '#8fb4ff',
  error: '#ff6b7a',
  success: '#3fe0a5',
  launch: '#5cc8ff',
  intro: '#5cc8ff',
  thinking: '#5cc8ff',
  talking: '#5cc8ff',
  warning: '#ffb547',
  pointing: '#5cc8ff',
  sleeping: '#5cc8ff',
}

export function easeInOutCubic(t: number): number {
  const k = Math.min(Math.max(t, 0), 1)

  return k < 0.5
    ? 4 * k * k * k
    : 1 - Math.pow(-2 * k + 2, 3) / 2
}

export function easeOutBack(t: number): number {
  const k = Math.min(Math.max(t, 0), 1)
  const c1 = 1.4
  const c3 = c1 + 1

  return 1 + c3 * Math.pow(k - 1, 3) + c1 * Math.pow(k - 1, 2)
}

/** Línea de tiempo de la salida (ms desde que entra en `launch`). */
export const LAUNCH_TIMELINE = {
  crouchEnd: 280,
  flightEnd: 1300,
  settleEnd: 1650,
} as const
