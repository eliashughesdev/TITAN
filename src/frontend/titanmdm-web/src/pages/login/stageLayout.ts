/*
 * Geometría del escenario 3D del login. Vive aparte para que la página
 * de login pueda usarla sin cargar three.js (que se importa en diferido
 * junto con TitanLoginStage).
 */

import type { StagePoint } from '../../components/titan3d/TitanRobot3D'

export type { StagePoint }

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
