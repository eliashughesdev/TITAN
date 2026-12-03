/* Recursos de la presentación de asistentes (precarga en el login). */

export const FIORELLA_SPRITES = {
  walk: '/fiorella-jump.png',
  idle: '/fiorella-point.png',
} as const

export function preloadIntroAssets(): void {
  if (typeof Image === 'undefined') {
    return
  }

  for (const src of Object.values(FIORELLA_SPRITES)) {
    const image = new Image()
    image.decoding = 'async'
    image.src = src
  }
}
