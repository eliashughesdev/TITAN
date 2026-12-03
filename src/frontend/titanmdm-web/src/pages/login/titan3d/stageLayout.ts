/*
 * Utilidades livianas del escenario 3D. Viven aparte para que la
 * página de login pueda usarlas sin cargar three.js (que se importa
 * en diferido junto con TitanLoginStage).
 */

export interface StagePoint {
  /** Centro horizontal en px de viewport. */
  x: number
  /** Línea de los pies en px de viewport. */
  y: number
  /** Altura deseada del robot en px. */
  height: number
}

export function isNarrowStage(width: number): boolean {
  return width < 720
}

/** Posición de Titan durante la presentación de asistentes. */
export function heroPoint(width: number, height: number): StagePoint {
  const narrow = isNarrowStage(width)

  return {
    x: width * (narrow ? 0.3 : 0.4),
    y: height * (narrow ? 0.7 : 0.76),
    height: Math.min(height * (narrow ? 0.34 : 0.5), narrow ? 250 : 400),
  }
}

export function supportsWebGL(): boolean {
  if (typeof document === 'undefined') {
    return false
  }

  try {
    const canvas = document.createElement('canvas')

    return Boolean(
      canvas.getContext('webgl2') ?? canvas.getContext('webgl'),
    )
  } catch {
    return false
  }
}

export function prefersReducedMotion(): boolean {
  return (
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches
  )
}
