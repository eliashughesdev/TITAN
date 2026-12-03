export type DevicePlatform = 'ios' | 'android' | 'windows' | 'other'

/*
 * iPadOS 13+ se presenta como "Macintosh" (modo escritorio): se
 * distingue de un Mac real porque tiene pantalla táctil.
 */
export function detectPlatform(
  userAgent: string = navigator.userAgent,
  platform: string = navigator.platform ?? '',
  maxTouchPoints: number = navigator.maxTouchPoints ?? 0,
): DevicePlatform {
  if (/iPhone|iPad|iPod/i.test(userAgent)) {
    return 'ios'
  }

  if ((platform === 'MacIntel' || /Macintosh/i.test(userAgent)) && maxTouchPoints > 1) {
    return 'ios'
  }

  if (/Android/i.test(userAgent)) {
    return 'android'
  }

  if (/Windows/i.test(userAgent)) {
    return 'windows'
  }

  return 'other'
}

/* Safari es el único navegador de iOS que puede agregar una PWA. */
export function isIosSafari(userAgent: string = navigator.userAgent): boolean {
  return /Safari/i.test(userAgent) && !/CriOS|FxiOS|EdgiOS|OPiOS|GSA/i.test(userAgent)
}
