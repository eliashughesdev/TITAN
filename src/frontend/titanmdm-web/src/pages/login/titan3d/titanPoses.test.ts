import { describe, expect, it } from 'vitest'

import {
  BASE_POSE,
  JOINTS,
  MODE_POSES,
  dampPose,
  easeInOutCubic,
  mixPose,
  poseFor,
  type TitanStageMode,
} from './titanPoses'
import { heroPoint } from './stageLayout'

const MODES = Object.keys(MODE_POSES) as TitanStageMode[]

describe('titanPoses', () => {
  it('cada modo produce una pose completa y finita', () => {
    for (const mode of MODES) {
      const pose = poseFor(mode)

      for (const joint of JOINTS) {
        expect(Number.isFinite(pose[joint]), `${mode}.${joint}`).toBe(true)
      }
    }
  })

  it('con la clave oculta Titan se cubre el visor con ambas manos', () => {
    const pose = poseFor('password')

    expect(pose.shLX).toBeLessThan(-1.2)
    expect(pose.shRX).toBeLessThan(-1.2)
    // Simetría espejo entre ambos brazos.
    expect(pose.shLY).toBeCloseTo(-pose.shRY)
    expect(pose.shLZ).toBeCloseTo(-pose.shRZ)
  })

  it('al mostrar la clave baja una mano y aparta la mirada', () => {
    const hidden = poseFor('password')
    const shown = poseFor('password', { showPassword: true })

    expect(shown.shRX).toBe(BASE_POSE.shRX)
    expect(shown.headY).toBeLessThan(-0.5)
    expect(shown.shLX).toBe(hidden.shLX)
  })

  it('mixPose interpola solo las articulaciones indicadas', () => {
    const mixed = mixPose(BASE_POSE, { headX: 1 }, 0.5)

    expect(mixed.headX).toBeCloseTo(0.5)
    expect(mixed.shLX).toBe(BASE_POSE.shLX)
  })

  it('dampPose converge hacia el objetivo sin pasarse', () => {
    const current = { ...BASE_POSE }
    const target = poseFor('success')

    for (let i = 0; i < 240; i++) {
      dampPose(current, target, 9, 1 / 60)
    }

    expect(current.shRZ).toBeCloseTo(target.shRZ, 3)
  })

  it('las curvas de easing respetan los extremos', () => {
    expect(easeInOutCubic(0)).toBe(0)
    expect(easeInOutCubic(1)).toBe(1)
    expect(easeInOutCubic(2)).toBe(1)
  })

  it('el punto de presentación queda dentro de la pantalla', () => {
    for (const [w, h] of [[1440, 900], [390, 844], [1920, 1080]]) {
      const point = heroPoint(w, h)

      expect(point.x).toBeGreaterThan(0)
      expect(point.x).toBeLessThan(w)
      expect(point.y - point.height).toBeGreaterThan(0)
      expect(point.y).toBeLessThan(h)
    }
  })
})
