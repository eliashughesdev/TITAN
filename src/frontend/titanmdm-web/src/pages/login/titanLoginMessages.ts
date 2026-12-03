import type { TitanLoginRobotMode } from './TitanLoginRobot'

/* Texto de estado que acompaña a Titan en el login. */
export function getMessage(
  mode: TitanLoginRobotMode,
  showPassword: boolean,
): string {
  switch (mode) {
    case 'email':
      return 'Identificación del operador.'

    case 'password':
      return showPassword
        ? 'Visor desviado. Tu clave sigue siendo tuya.'
        : 'Protocolo de privacidad activo.'

    case 'authenticating':
      return 'Validando identidad y autorización...'

    case 'error':
      return 'Acceso no validado.'

    case 'success':
      return 'Identidad confirmada. Acceso autorizado.'

    case 'launch':
      return 'Inicializando TitanMDM...'

    default:
      return 'Sistema de acceso Titan en espera.'
  }
}
