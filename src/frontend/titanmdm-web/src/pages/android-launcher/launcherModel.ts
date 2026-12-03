export type LauncherInstallType =
  | 'AVAILABLE'
  | 'FORCE_INSTALLED'
  | 'REQUIRED_FOR_SETUP'

export interface LauncherApplication {
  packageName: string
  label: string
  installType: LauncherInstallType
  visible: boolean
  availability?: 'selected' | 'manual'
}

export interface LauncherDraft {
  companyName: string
  welcomeMessage: string
  primaryColor: string
  backgroundColor: string
  wallpaperUrl?: string
  logoUrl?: string
  gridColumns?: number
  secondaryColor?: string
  textColor?: string
  cardColor?: string
  cardTextColor?: string
  buttonColor?: string
  borderRadius?: number
  cardOpacity?: number
  shadowIntensity?: number
  iconSize?: number
  gridGap?: number
  imageFit?: 'cover' | 'contain' | 'center'
  themePreset?: 'corporate' | 'dark' | 'custom'
  profileId?: string
  publicationId?: string
  configVersion?: number
  updatedAt?: string
  packageName: string
  activityName: string
  requiredForSetup: boolean
  /** Bloqueos del equipo: los aplica TitanMDM Agent como Device Owner. */
  persistentHome: boolean
  lockStatusBar: boolean
  lockSystemKeys: boolean
  schemaVersion: 1 | 2
  applications: LauncherApplication[]
}

export const DEFAULT_PRIMARY_COLOR = '#16A36A'
export const DEFAULT_BACKGROUND_COLOR = '#0B1720'

export const createLauncherDraft = (): LauncherDraft => ({
  companyName: 'TitanMDM Enterprise',
  welcomeMessage: 'Dispositivo corporativo',
  primaryColor: DEFAULT_PRIMARY_COLOR,
  backgroundColor: DEFAULT_BACKGROUND_COLOR,
  wallpaperUrl: '',
  logoUrl: '',
  gridColumns: 4,
  secondaryColor: '#0E7C54',
  textColor: '#F4F7F8',
  cardColor: '#142831',
  cardTextColor: '#F4F7F8',
  buttonColor: '#16A36A',
  borderRadius: 18,
  cardOpacity: 100,
  shadowIntensity: 24,
  iconSize: 56,
  gridGap: 12,
  imageFit: 'cover',
  themePreset: 'corporate',
  packageName: 'com.titanmdm.agent',
  activityName: 'com.titanmdm.agent.launcher.TitanLauncherActivity',
  requiredForSetup: true,
  persistentHome: true,
  lockStatusBar: true,
  lockSystemKeys: false,
  schemaVersion: 2,
  applications: [],
})

const brandingColorPattern = /^#[0-9A-Fa-f]{6}$/
const blockedHostSuffixes = [
  'localhost',
  'local',
  'internal',
  'localdomain',
  'lan',
  'home',
  'home.arpa',
  'intranet',
]
const imageExtensionPattern = /\.(png|jpe?g|webp)$/i

export function isAssetToken(value: string): boolean {
  return /^titan-asset:[0-9a-fA-F-]{36}$/.test(value.trim())
}

export function contrastRatio(foreground: string, background: string): number {
  const fg = relativeLuminance(foreground)
  const bg = relativeLuminance(background)
  const lighter = Math.max(fg, bg)
  const darker = Math.min(fg, bg)
  return (lighter + 0.05) / (darker + 0.05)
}

export function hasReadableContrast(foreground: string, background: string): boolean {
  return contrastRatio(foreground, background) >= 4.5
}

function relativeLuminance(color: string): number {
  const hex = color.replace('#', '')
  const channels = [0, 2, 4].map((offset) => {
    const value = Number.parseInt(hex.slice(offset, offset + 2), 16) / 255
    return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2]
}

export function isValidLauncherResourceUrl(value: string): boolean {
  const raw = value.trim()
  if (!raw) return true
  if (isAssetToken(raw)) return true
  if (raw.length > 2048 || raw.includes('\\') || raw.includes('@') || raw.includes(' ')) {
    return false
  }
  if (/^data:/i.test(raw) || /base64/i.test(raw)) return false

  try {
    const url = new URL(raw)
    if (url.protocol !== 'https:' || url.username || url.password) return false
    const host = url.hostname.replace(/\.$/, '').toLowerCase()
    if (!host || /^\d+$/.test(host) || isBlockedHost(host) || isPrivateAddress(host)) {
      return false
    }
    return imageExtensionPattern.test(decodeURIComponent(url.pathname))
  } catch {
    return false
  }
}

function isBlockedHost(host: string): boolean {
  if (host === 'metadata' || host === 'metadata.google.internal') return true
  if (host.endsWith('.nip.io') || host.endsWith('.sslip.io')) return true
  return blockedHostSuffixes.some(
    (suffix) => host === suffix || host.endsWith(`.${suffix}`),
  )
}

function isPrivateAddress(host: string): boolean {
  const ipv4 = host.match(/^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/)
  if (!ipv4) {
    return host === '::1' || host.startsWith('fe80:') || host.startsWith('fc') || host.startsWith('fd')
  }
  const octets = ipv4.slice(1).map(Number)
  if (octets.some((octet) => octet > 255)) return true
  const [a, b] = octets
  return a === 0 || a === 10 || a === 127 ||
    (a === 100 && b >= 64 && b <= 127) ||
    (a === 169 && b === 254) ||
    (a === 172 && b >= 16 && b <= 31) ||
    (a === 192 && b === 168) ||
    a >= 224
}

export function isValidBrandingColor(value: string): boolean {
  return brandingColorPattern.test(value.trim())
}

export function normalizeBrandingColor(
  value: unknown,
  fallback: string,
): string {
  return typeof value === 'string' && isValidBrandingColor(value)
    ? value.trim().toUpperCase()
    : fallback
}

export function buildLauncherConfiguration(draft: LauncherDraft) {
  return {
    schemaVersion: 2,
    titanProfileType: 'titan-launcher' as const,
    android: {
      kiosk: {
        enabled: false,
        applicationId: '',
      },
      applications: {
        allowAppInstallation: true,
        allowAppUninstallation: false,
        playStoreMode: 'WHITELIST' as const,
        packages: draft.applications.map((application) => ({
          packageName: application.packageName.trim(),
          label: application.label.trim() || application.packageName.trim(),
          installType: application.visible
            ? application.installType
            : 'BLOCKED' as const,
          visible: application.visible,
        })),
      },
      launcher: {
        enabled: true,
        packageName: draft.packageName.trim(),
        activityName: draft.activityName.trim(),
        companyName: draft.companyName.trim(),
        welcomeMessage: draft.welcomeMessage.trim(),
        primaryColor: draft.primaryColor.trim().toUpperCase(),
        backgroundColor: draft.backgroundColor.trim().toUpperCase(),
        wallpaperUrl: (draft.wallpaperUrl || '').trim(),
        logoUrl: (draft.logoUrl || '').trim(),
        gridColumns: draft.gridColumns || 4,
        secondaryColor: draft.secondaryColor,
        textColor: draft.textColor,
        cardColor: draft.cardColor,
        cardTextColor: draft.cardTextColor,
        buttonColor: draft.buttonColor,
        borderRadius: draft.borderRadius,
        cardOpacity: draft.cardOpacity,
        shadowIntensity: draft.shadowIntensity,
        iconSize: draft.iconSize,
        gridGap: draft.gridGap,
        imageFit: draft.imageFit || 'cover',
        themePreset: draft.themePreset || 'corporate',
        profileId: (draft.profileId || '').trim(),
        publicationId: (draft.publicationId || '').trim(),
        configVersion: draft.configVersion && draft.configVersion > 0
          ? draft.configVersion
          : undefined,
        updatedAt: (draft.updatedAt || '').trim(),
        requiredForSetup: draft.requiredForSetup,
        persistentHome: draft.persistentHome,
        lockStatusBar: draft.lockStatusBar,
        lockSystemKeys: draft.lockSystemKeys,
        schemaVersion: 2,
      },
    },
  }
}

function asObject(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? value as Record<string, unknown>
    : null
}

function asString(value: unknown, fallback: string): string {
  return typeof value === 'string' ? value : fallback
}

function bounded(value: unknown, minimum: number, maximum: number, fallback: number): number {
  const parsed = Number(value)
  return Number.isInteger(parsed) && parsed >= minimum && parsed <= maximum ? parsed : fallback
}

function isInstallType(value: unknown): value is LauncherInstallType {
  return value === 'AVAILABLE' ||
    value === 'FORCE_INSTALLED' ||
    value === 'REQUIRED_FOR_SETUP'
}

export function parseLauncherConfiguration(
  configurationJson: string,
): LauncherDraft | null {
  try {
    const root = asObject(JSON.parse(configurationJson))
    const android = asObject(root?.android)
    const launcher = asObject(android?.launcher)

    if (launcher?.enabled !== true) return null

    const defaults = createLauncherDraft()
    const applications = asObject(android?.applications)
    const packages = Array.isArray(applications?.packages)
      ? applications.packages
      : []

    return {
      companyName: asString(launcher.companyName, defaults.companyName),
      welcomeMessage: asString(launcher.welcomeMessage, defaults.welcomeMessage),
      primaryColor: normalizeBrandingColor(launcher.primaryColor, defaults.primaryColor),
      backgroundColor: normalizeBrandingColor(launcher.backgroundColor, defaults.backgroundColor),
      wallpaperUrl: asString(launcher.wallpaperUrl, ''),
      logoUrl: asString(launcher.logoUrl, ''),
      gridColumns: [3, 4, 5].includes(Number(launcher.gridColumns)) ? Number(launcher.gridColumns) : 4,
      secondaryColor: normalizeBrandingColor(launcher.secondaryColor, '#0E7C54'),
      textColor: normalizeBrandingColor(launcher.textColor, '#F4F7F8'),
      cardColor: normalizeBrandingColor(launcher.cardColor, '#142831'),
      cardTextColor: normalizeBrandingColor(launcher.cardTextColor, '#F4F7F8'),
      buttonColor: normalizeBrandingColor(launcher.buttonColor, '#16A36A'),
      borderRadius: bounded(launcher.borderRadius, 0, 32, 18),
      cardOpacity: bounded(launcher.cardOpacity, 0, 100, 100),
      shadowIntensity: bounded(launcher.shadowIntensity, 0, 100, 24),
      iconSize: bounded(launcher.iconSize, 40, 96, 56),
      gridGap: bounded(launcher.gridGap, 4, 32, 12),
      imageFit: launcher.imageFit === 'contain' || launcher.imageFit === 'center' ? launcher.imageFit : 'cover',
      themePreset: launcher.themePreset === 'dark' || launcher.themePreset === 'custom' ? launcher.themePreset : 'corporate',
      profileId: asString(launcher.profileId, ''),
      publicationId: asString(launcher.publicationId, ''),
      configVersion: Number(launcher.configVersion) > 0 ? Number(launcher.configVersion) : undefined,
      updatedAt: asString(launcher.updatedAt, ''),
      packageName: asString(launcher.packageName, defaults.packageName),
      activityName: asString(launcher.activityName, defaults.activityName),
      requiredForSetup: typeof launcher.requiredForSetup === 'boolean'
        ? launcher.requiredForSetup
        : defaults.requiredForSetup,
      // Perfiles guardados antes de estos campos: HOME fijo, sin bloqueos.
      persistentHome: typeof launcher.persistentHome === 'boolean' ? launcher.persistentHome : true,
      lockStatusBar: launcher.lockStatusBar === true,
      lockSystemKeys: launcher.lockSystemKeys === true,
      schemaVersion: launcher.schemaVersion === 1 ? 1 : 2,
      applications: packages.flatMap((value) => {
        const application = asObject(value)
        const packageName = asString(application?.packageName, '').trim()
        if (!packageName || packageName === asString(launcher.packageName, defaults.packageName)) {
          return []
        }

        const rawInstallType = application?.installType
        const visible = application?.visible !== false && rawInstallType !== 'BLOCKED'
        return [{
          packageName,
          label: asString(application?.label, packageName),
          installType: isInstallType(rawInstallType) ? rawInstallType : 'AVAILABLE',
          visible,
        }]
      }),
    }
  } catch {
    return null
  }
}

export function moveLauncherApplication(
  applications: LauncherApplication[],
  index: number,
  direction: -1 | 1,
): LauncherApplication[] {
  const destination = index + direction
  if (index < 0 || destination < 0 || destination >= applications.length) {
    return applications
  }

  const next = [...applications]
  ;[next[index], next[destination]] = [next[destination], next[index]]
  return next
}

/** Prefijo que el backend usa para las publicaciones solo locales (on-premise). */
export const LOCAL_PUBLICATION_PREFIX = 'titanmdm-local/'

export function isLocalPublication(googlePolicyName?: string | null): boolean {
  return !!googlePolicyName?.startsWith(LOCAL_PUBLICATION_PREFIX)
}

/**
 * Mensaje tras publicar: distingue Google de la publicación local, que
 * reciben las CK65 con TitanMDM Agent desde este servidor, y muestra los
 * avisos (por ejemplo, logo/fondo omitidos).
 */
export function describePublishResult(result: {
  policyVersion: number
  googlePolicyName: string
  warnings?: string[] | null
}): string {
  const base = isLocalPublication(result.googlePolicyName)
    ? `Versión ${result.policyVersion} publicada en modo local (on-premise). Asigna los equipos: las CK65 con TitanMDM Agent la reciben desde este servidor en su próxima sincronización.`
    : `Versión ${result.policyVersion} publicada en Google. No queda aplicada hasta que Titan Launcher confirme RestrictionsManager.`

  const extra = (result.warnings ?? []).filter(
    (warning) => !warning.startsWith('Publicada en modo local'),
  )

  return extra.length > 0 ? `${base} Avisos: ${extra.join(' ')}` : base
}
