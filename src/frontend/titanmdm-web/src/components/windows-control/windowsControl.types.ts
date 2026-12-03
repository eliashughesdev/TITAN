import type {
  ReactNode,
} from 'react'

export type WindowsControlTab =
  | 'overview'
  | 'inventory'
  | 'security'
  | 'updates'
  | 'processes'
  | 'services'
  | 'software'
  | 'actions'
  | 'commands'

export type JsonObject =
  Record<string, unknown>

export interface CommandDefinition {
  type: string
  label: string
  description: string
  icon: ReactNode
}

export interface WindowsProcessItem {
  processId: number
  name: string
  workingSetBytes: number
  startTimeUtc: string | null
}

export interface WindowsServiceItem {
  name: string
  displayName: string | null
  imagePath: string | null
  startType: string | null
  serviceType: string | null
}

export interface WindowsApplicationItem {
  name: string
  version: string | null
  publisher: string | null
  installLocation: string | null
  uninstallString: string | null
}

export interface UninstallTarget {
  name: string
  productCode: string
  executable: string
  arguments: string
}

export interface SecurityView {
  available: boolean

  defenderAvailable: boolean
  defenderRealTime: boolean | null
  defenderVersion: string | null

  firewallAvailable: boolean
  firewallEnabledProfiles: number | null

  bitLockerAvailable: boolean
  bitLockerProtected: boolean | null

  tpmAvailable: boolean
  tpmPresent: boolean | null
  tpmReady: boolean | null

  secureBoot: boolean | null
  uacEnabled: boolean | null
  pendingReboot: boolean | null
  remoteDesktopEnabled: boolean | null
}

export interface UpdateHistoryItem {
  title: string
  date: string | null
  resultCode: number | null
  hResult: number | null
}

export interface AvailableWindowsUpdate {
  title: string
  kbArticleIds: string[]
  severity: string | null
  rebootRequired: boolean | null
  isDownloaded: boolean | null
  eulaAccepted: boolean | null
}

export interface UpdateView {
  available: boolean

  serviceStatus: string
  serviceQuerySucceeded: boolean

  pendingReboot: boolean | null

  historyAvailable: boolean
  history: UpdateHistoryItem[]

  availableUpdatesAvailable: boolean
  availableUpdates: AvailableWindowsUpdate[]

  collectedAtUtc: string | null
}

export type SendWindowsCommand =
  (
    commandType: string,
    payload?: Record<string, unknown>,
  ) => Promise<void>

export interface InventoryDeviceView {
  computerName: string | null
  userName: string | null
  domainName: string | null
  manufacturer: string | null
  model: string | null
  serialNumber: string | null
  cpuName: string | null
  totalMemoryBytes: number | null
  operatingSystem: string | null
  operatingSystemVersion: string | null
  osArchitecture: string | null
  currentBuild: string | null
  productName: string | null
  displayVersion: string | null
  installDateUtc: string | null
  systemDrive: string | null
  systemDriveFreeBytes: number | null
  systemDriveTotalBytes: number | null
  agentVersion: string | null
  /** Hilos lógicos (Environment.ProcessorCount; agentes anteriores). */
  processorCount: number | null
  biosVersion: string | null
  /** Características ampliadas (agente 2026-12 en adelante). */
  hardware: InventoryHardwareView | null
}

export interface InventoryHardwareView {
  cpuManufacturer: string | null
  cpuCores: number | null
  cpuLogicalProcessors: number | null
  cpuMaxClockMhz: number | null
  cpuSockets: number | null
  memoryModules: number | null
  memorySpeedMhz: number | null
  gpuName: string | null
  gpuMemoryBytes: number | null
  motherboard: string | null
  systemType: string | null
  formFactor: string | null
  biosReleaseDateUtc: string | null
  lastBootUtc: string | null
}

export interface InventoryDiskView {
  name: string
  driveType: string | null
  fileSystem: string | null
  volumeLabel: string | null
  totalBytes: number
  freeBytes: number
}

export interface InventoryNetworkView {
  name: string
  description: string | null
  interfaceType: string | null
  operationalStatus: string | null
  macAddress: string | null
  speed: number | null
  ipAddresses: string[]
}

export interface InventoryView {
  available: boolean
  collectedAtUtc: string | null
  device: InventoryDeviceView | null
  disks: InventoryDiskView[]
  network: InventoryNetworkView[]
}