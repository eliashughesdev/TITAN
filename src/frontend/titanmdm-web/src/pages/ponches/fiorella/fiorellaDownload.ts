import apiClient from '../../../api/apiClient'

/**
 * Archivos que genera Fiorella (Excel de ponches). El servicio de
 * Ponches devuelve la acción { type: 'download', url, filename }; antes
 * la consola la ignoraba y el usuario nunca recibía el archivo aunque
 * Fiorella dijera "exportación completa".
 */
const SAFE_NAME = /^[A-Za-z0-9_-]+\.xlsx$/

export function downloadActionOf(action: unknown): { filename: string } | null {
  if (!action || typeof action !== 'object') {
    return null
  }

  const value = action as { type?: unknown; filename?: unknown; url?: unknown }

  if (value.type !== 'download') {
    return null
  }

  const fromUrl =
    typeof value.url === 'string'
      ? value.url.split('/').pop() ?? ''
      : ''

  const filename =
    typeof value.filename === 'string' && value.filename
      ? value.filename
      : decodeURIComponent(fromUrl)

  return SAFE_NAME.test(filename) ? { filename } : null
}

/** Descarga el archivo a través del API de TitanMDM (con sesión y permisos). */
export async function downloadFiorellaFile(filename: string): Promise<void> {
  const { data } = await apiClient.get<Blob>(
    `/ponches/fiorella/files/${encodeURIComponent(filename)}`,
    { responseType: 'blob' },
  )

  const url = URL.createObjectURL(data)

  try {
    const link = document.createElement('a')
    link.href = url
    link.download = filename
    link.rel = 'noopener'
    document.body.appendChild(link)
    link.click()
    link.remove()
  } finally {
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
}
