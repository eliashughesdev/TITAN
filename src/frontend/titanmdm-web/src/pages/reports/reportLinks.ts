export type ReportScope = 'windows' | 'android' | 'global'

/**
 * Destinos de cada indicador de Reportes, dentro del módulo actual
 * (Windows o Android) para no sacar al usuario de su espacio de trabajo.
 */
export function reportLinks(scope: ReportScope) {
  const workspace = scope === 'global' ? 'global' : scope
  const platform =
    scope === 'windows'
      ? '&platform=Windows'
      : scope === 'android'
        ? '&platform=Android'
        : ''

  return {
    devices: `/devices?workspace=${workspace}${platform}`,
    compliance: `/compliance?workspace=${workspace}`,
    security: `/security?workspace=${workspace}`,
    commands: `/automation?workspace=${workspace}`,
  }
}
