import { AxiosError, AxiosHeaders, type AxiosResponse } from 'axios'
import { describe, expect, it } from 'vitest'

import { loginErrorMessage } from './loginErrors'

function httpError(status: number, data: unknown = {}): AxiosError {
  const config = { headers: new AxiosHeaders() }
  const response = { status, data, statusText: '', headers: {}, config } as AxiosResponse

  return new AxiosError('error', 'ERR_BAD_REQUEST', config, null, response)
}

describe('loginErrorMessage', () => {
  it('401 conserva el mensaje de credenciales incorrectas', () => {
    expect(loginErrorMessage(httpError(401))).toBe('Correo electrónico o contraseña incorrectos.')
  })

  it('429 muestra el mensaje del servidor (cuenta bloqueada temporalmente)', () => {
    expect(
      loginErrorMessage(httpError(429, { message: 'Demasiados intentos fallidos. Intente de nuevo en 60 segundos.' })),
    ).toBe('Demasiados intentos fallidos. Intente de nuevo en 60 segundos.')
  })

  it('429 sin mensaje usa un texto claro por defecto', () => {
    expect(loginErrorMessage(httpError(429, ''))).toMatch(/Demasiados intentos/)
  })

  it('sin respuesta indica que no hay conexión', () => {
    expect(loginErrorMessage(new AxiosError('Network Error', 'ERR_NETWORK'))).toBe(
      'No fue posible conectar con el servidor TitanMDM.',
    )
  })

  it('otros estados conservan el mensaje genérico', () => {
    expect(loginErrorMessage(httpError(500))).toBe('No fue posible iniciar sesión. Inténtalo nuevamente.')
  })

  it('errores que no son HTTP conservan el mensaje inesperado', () => {
    expect(loginErrorMessage(new Error('x'))).toBe('Ocurrió un error inesperado.')
  })
})
