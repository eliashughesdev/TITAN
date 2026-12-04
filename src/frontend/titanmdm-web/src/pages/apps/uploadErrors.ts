import { isAxiosError } from 'axios'

/**
 * Mensaje claro al fallar la subida de un paquete. Antes se mostraba
 * siempre "No fue posible cargar el paquete" y se perdía el motivo real
 * (APK sin firma, archivo vacío, límite de tamaño del servidor web...).
 */
export function uploadErrorMessage(error: unknown): string {
  if (!isAxiosError(error)) {
    return 'No fue posible cargar el paquete.'
  }

  const status = error.response?.status
  const data = error.response?.data as
    | { message?: string; detail?: string; title?: string; errors?: Record<string, string[] | string> }
    | string
    | undefined

  if (status === 413 || (status === 404 && typeof data === 'string' && data.includes('404.13'))) {
    return 'El archivo supera el tamaño máximo que acepta el servidor web. Pida al administrador ampliar el límite (IIS maxAllowedContentLength).'
  }

  if (typeof data === 'object' && data) {
    const message = data.message ?? data.detail
    if (message) return `No fue posible cargar el paquete: ${message}`

    // Validación de ASP.NET (ValidationProblemDetails): errores por campo,
    // p. ej. "Failed to read the request form. Unexpected end of request content."
    const fieldErrors = Object.values(data.errors ?? {})
      .flatMap(value => (Array.isArray(value) ? value : [value]))
      .filter(Boolean)
    if (fieldErrors.length > 0) {
      const text = fieldErrors.join(' ')
      return /request form|end of request content|request body/i.test(text)
        ? `La subida se interrumpió antes de terminar (${text}). Intente de nuevo desde la red local; los archivos grandes tardan más por Wi-Fi o VPN.`
        : `No fue posible cargar el paquete: ${text}`
    }
  }

  if (status === 401) return 'Su sesión expiró. Inicie sesión de nuevo y vuelva a subir el paquete.'
  if (status === 403) return 'Su rol no permite subir paquetes al catálogo.'
  if (status && status >= 500) return `El servidor no pudo procesar el paquete (HTTP ${status}). Intente de nuevo; si persiste, revise el registro del servicio.`
  if (!error.response) return 'Se perdió la conexión durante la subida. Verifique la red e intente de nuevo.'

  return `No fue posible cargar el paquete (HTTP ${status}).`
}

/** Texto del botón mientras sube: porcentaje y MB enviados. */
export function uploadProgressLabel(loaded: number, total?: number): string {
  const mb = (value: number) => (value / 1024 / 1024).toFixed(1)

  if (!total || total <= 0) return `Subiendo… ${mb(loaded)} MB`

  const percent = Math.min(100, Math.round((loaded / total) * 100))

  return percent >= 100
    ? 'Procesando paquete…'
    : `Subiendo… ${percent}% (${mb(loaded)} de ${mb(total)} MB)`
}
