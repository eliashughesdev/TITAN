import axios from 'axios'

/*
 * Mensaje para el usuario cuando falla el inicio de sesion.
 * Conserva los textos historicos y agrega el caso 429 (limite de intentos
 * o cuenta bloqueada temporalmente por el API).
 */
export function loginErrorMessage(error: unknown): string {
  if (!axios.isAxiosError(error)) {
    return 'Ocurrió un error inesperado.'
  }

  const status = error.response?.status

  if (status === 401) {
    return 'Correo electrónico o contraseña incorrectos.'
  }

  if (status === 429) {
    const data = error.response?.data as { message?: unknown } | undefined
    const serverMessage = typeof data?.message === 'string' ? data.message.trim() : ''

    return serverMessage || 'Demasiados intentos de inicio de sesión. Espere unos minutos e intente de nuevo.'
  }

  if (!error.response) {
    return 'No fue posible conectar con el servidor TitanMDM.'
  }

  return 'No fue posible iniciar sesión. Inténtalo nuevamente.'
}
