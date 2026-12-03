/*
 * Content-Security-Policy de TitanMDM (fase 1 del informe de mejoras).
 *
 * Mitiga el robo del token (sessionStorage) via XSS: solo se ejecutan
 * scripts propios y el cargador de Managed Google Play. Se inyecta como
 * <meta> SOLO en el build de produccion (el servidor de desarrollo de Vite
 * usa scripts inline para HMR) y el web.config de IIS la envia tambien como
 * cabecera, con frame-ancestors (que el <meta> no admite).
 *
 * Desactivar sin tocar codigo: compilar con TITAN_CSP=off.
 *
 * Origenes externos permitidos y por que:
 *   - apis.google.com / *.gstatic.com: iframe de Managed Google Play (gapi).
 *   - play.google.com / *.google.com: el propio iframe de Google Play.
 *   - img https:  teselas de OpenStreetMap e iconos de apps de Google Play.
 *   - login.microsoftonline.com: formularios del inicio de sesion Entra ID.
 */

export const CSP_DIRECTIVES: Readonly<Record<string, readonly string[]>> = {
  'default-src': ["'self'"],
  'script-src': ["'self'", 'https://apis.google.com', 'https://www.gstatic.com', 'https://ssl.gstatic.com'],
  'style-src': ["'self'", "'unsafe-inline'"],
  'img-src': ["'self'", 'data:', 'blob:', 'https:'],
  'font-src': ["'self'", 'data:'],
  'connect-src': ["'self'", 'ws:', 'wss:', 'https://apis.google.com'],
  'frame-src': ["'self'", 'blob:', 'https://play.google.com', 'https://*.google.com'],
  'worker-src': ["'self'", 'blob:'],
  'media-src': ["'self'", 'blob:', 'data:'],
  'manifest-src': ["'self'"],
  'object-src': ["'none'"],
  'base-uri': ["'self'"],
  'form-action': ["'self'", 'https://login.microsoftonline.com'],
}

/** Directivas que un <meta> ignora y solo valen como cabecera HTTP. */
export const HEADER_ONLY_DIRECTIVES: Readonly<Record<string, readonly string[]>> = {
  'frame-ancestors': ["'self'"],
}

export function buildCsp(directives: Readonly<Record<string, readonly string[]>> = CSP_DIRECTIVES): string {
  return Object.entries(directives)
    .map(([name, values]) => `${name} ${values.join(' ')}`)
    .join('; ')
}

export function buildCspHeader(): string {
  return buildCsp({ ...CSP_DIRECTIVES, ...HEADER_ONLY_DIRECTIVES })
}

export function isCspEnabled(env: Record<string, string | undefined>): boolean {
  return (env.TITAN_CSP ?? '').trim().toLowerCase() !== 'off'
}

export function injectCspMeta(html: string, policy: string = buildCsp()): string {
  if (/http-equiv=["']Content-Security-Policy["']/i.test(html)) {
    return html
  }

  const meta = `<meta http-equiv="Content-Security-Policy" content="${policy}" />`

  return html.replace(/<meta charset="UTF-8" \/>/i, match => `${match}\n    ${meta}`)
}
