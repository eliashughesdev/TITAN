import {
  Boxes,
} from 'lucide-react'

import type {
  DeviceCommand,
} from '../../api/deviceCommandsApi'

import type {
  InventoryView,
} from './windowsControl.types'

import {
  formatBytes,
  formatDate,
  prettyResult,
} from './windowsControl.utils'

interface Attribute {
  label: string
  value:
    string
    | number
    | null
    | undefined
}

function mhz(value: number | null | undefined) {
  if (!value) return null

  return value >= 1000
    ? `${(value / 1000).toFixed(2)} GHz`
    : `${value} MHz`
}

function uptime(lastBootUtc: string | null | undefined) {
  if (!lastBootUtc) return null

  const started = Date.parse(lastBootUtc)
  if (Number.isNaN(started)) return null

  const hours = Math.max(0, Math.floor((Date.now() - started) / 3_600_000))
  const days = Math.floor(hours / 24)

  return days > 0
    ? `${days} d ${hours % 24} h`
    : `${hours} h`
}

/**
 * Procesador, memoria y placa: lo que pide soporte para dimensionar
 * un equipo. Con un agente anterior solo hay nombre del CPU, hilos y RAM.
 */
function hardwareAttributes(
  device:
    InventoryView['device'],
): Attribute[] {
  if (!device) {
    return []
  }

  const hw = device.hardware

  const memory = device.totalMemoryBytes
    ? [
        formatBytes(device.totalMemoryBytes),
        hw?.memoryModules
          ? `${hw.memoryModules} ${hw.memoryModules === 1 ? 'módulo' : 'módulos'}`
          : null,
        hw?.memorySpeedMhz ? `${hw.memorySpeedMhz} MHz` : null,
      ]
        .filter(Boolean)
        .join(' · ')
    : null

  return [
    {
      label: 'Procesador',
      value: device.cpuName,
    },
    {
      label: 'Núcleos físicos',
      value: hw?.cpuCores ?? null,
    },
    {
      label: 'Hilos (procesadores lógicos)',
      value: hw?.cpuLogicalProcessors ?? device.processorCount,
    },
    {
      label: 'Velocidad máxima',
      value: mhz(hw?.cpuMaxClockMhz),
    },
    {
      label: 'Memoria RAM',
      value: memory,
    },
    {
      label: 'Gráficos',
      value: hw?.gpuName
        ? hw.gpuMemoryBytes
          ? `${hw.gpuName} (${formatBytes(hw.gpuMemoryBytes)})`
          : hw.gpuName
        : null,
    },
    {
      label: 'Tipo de equipo',
      value: hw?.formFactor ?? null,
    },
    {
      label: 'Placa base',
      value: hw?.motherboard ?? null,
    },
    {
      label: 'BIOS',
      value: [
        device.biosVersion,
        hw?.biosReleaseDateUtc ? formatDate(hw.biosReleaseDateUtc) : null,
      ]
        .filter(Boolean)
        .join(' · ') || null,
    },
    {
      label: 'Encendido desde hace',
      value: uptime(hw?.lastBootUtc),
    },
    {
      label: 'Disco del sistema',
      value: device.systemDriveTotalBytes
        ? `${device.systemDrive ?? ''} ${formatBytes(device.systemDriveTotalBytes)}`.trim()
        : device.systemDrive,
    },
    {
      label: 'Espacio libre en sistema',
      value: device.systemDriveFreeBytes
        ? formatBytes(
            device.systemDriveFreeBytes,
          )
        : null,
    },
  ]
}

function deviceAttributes(
  device:
    InventoryView['device'],
): Attribute[] {
  if (!device) {
    return []
  }

  return [
    {
      label: 'Nombre del equipo',
      value: device.computerName,
    },
    {
      label: 'Usuario',
      value: device.userName,
    },
    {
      label: 'Dominio',
      value: device.domainName,
    },
    {
      label: 'Fabricante',
      value: device.manufacturer,
    },
    {
      label: 'Modelo',
      value: device.model,
    },
    {
      label: 'Número de serie',
      value: device.serialNumber,
    },
    {
      label: 'Edición de Windows',
      value: device.productName,
    },
    {
      label: 'Versión',
      value: device.operatingSystemVersion,
    },
    {
      label: 'Build',
      value: device.currentBuild,
    },
    {
      label: 'Versión publicada',
      value: device.displayVersion,
    },
    {
      label: 'Arquitectura',
      value: device.osArchitecture,
    },
    {
      label: 'Agente instalado',
      value: device.agentVersion,
    },
    {
      label: 'Instalado el',
      value: device.installDateUtc
        ? formatDate(
            device.installDateUtc,
          )
        : null,
    },
  ]
}

interface Props {
  inventory: InventoryView

  technical?:
    DeviceCommand | null
}

export function InventoryResult({
  inventory,
  technical = null,
}: Props) {
  const device =
    inventory.device

  return (
    <>
      {device && (
        <>
          <h3 className="windows-control-subtitle">
            Hardware
          </h3>
          <div className="windows-control-fields">
            {hardwareAttributes(
              device,
            ).map(
              attribute => (
                <div key={attribute.label}>
                  <span>
                    {attribute.label}
                  </span>

                  <strong>
                    {attribute.value
                      ?? 'N/D'}
                  </strong>
                </div>
              ),
            )}
          </div>

          <h3 className="windows-control-subtitle">
            Equipo y sistema operativo
          </h3>
        </>
      )}

      {device && (
        <div className="windows-control-fields">
          {deviceAttributes(
            device,
          ).map(
            attribute => (
              <div key={attribute.label}>
                <span>
                  {attribute.label}
                </span>

                <strong>
                  {attribute.value
                    ?? 'N/D'}
                </strong>
              </div>
            ),
          )}
        </div>
      )}

      {inventory.disks.length > 0 && (
        <div className="windows-control-table-wrapper">
          <table className="windows-control-table">
            <thead>
              <tr>
                <th>
                  Disco
                </th>

                <th>
                  Etiqueta
                </th>

                <th>
                  Sistema de archivos
                </th>

                <th>
                  Capacidad total
                </th>

                <th>
                  Espacio libre
                </th>
              </tr>
            </thead>

            <tbody>
              {inventory.disks.map(
                disk => (
                  <tr key={disk.name}>
                    <td>
                      <strong>
                        {disk.name}
                      </strong>
                    </td>

                    <td>
                      {disk.volumeLabel
                        ?? 'N/D'}
                    </td>

                    <td>
                      {disk.fileSystem
                        ?? 'N/D'}
                    </td>

                    <td>
                      {formatBytes(
                        disk.totalBytes,
                      )}
                    </td>

                    <td>
                      {formatBytes(
                        disk.freeBytes,
                      )}
                    </td>
                  </tr>
                ),
              )}
            </tbody>
          </table>
        </div>
      )}

      {inventory.network.length > 0 && (
        <div className="windows-control-table-wrapper">
          <table className="windows-control-table">
            <thead>
              <tr>
                <th>
                  Adaptador
                </th>

                <th>
                  Tipo
                </th>

                <th>
                  Estado
                </th>

                <th>
                  MAC
                </th>

                <th>
                  Direcciones IP
                </th>
              </tr>
            </thead>

            <tbody>
              {inventory.network.map(
                adapter => (
                  <tr key={adapter.macAddress ?? adapter.name}>
                    <td>
                      <strong>
                        {adapter.name}
                      </strong>
                    </td>

                    <td>
                      {adapter.interfaceType
                        ?? 'N/D'}
                    </td>

                    <td>
                      {adapter.operationalStatus
                        ?? 'N/D'}
                    </td>

                    <td>
                      {adapter.macAddress
                        ?? 'N/D'}
                    </td>

                    <td>
                      {
                        adapter
                          .ipAddresses
                          .length
                        > 0
                          ? adapter
                              .ipAddresses
                              .join(', ')
                          : 'Sin dirección'
                      }
                    </td>
                  </tr>
                ),
              )}
            </tbody>
          </table>
        </div>
      )}

      {inventory.collectedAtUtc && (
        <div className="windows-command-item__meta">
          <span>
            Recopilado:{' '}
            {formatDate(
              inventory.collectedAtUtc,
            )}
          </span>
        </div>
      )}

      {technical && (
        <details className="windows-command-details">
          <summary>
            Ver detalle técnico
          </summary>

          <pre className="windows-control-json">
            {prettyResult(
              technical,
            )}
          </pre>
        </details>
      )}
    </>
  )
}

export function InventoryResultCard({
  inventory,
  technical = null,
}: Props) {
  return (
    <article className="windows-control-card windows-control-card--wide">
      <header>
        <Boxes size={18} />

        <h2>
          Inventario completo
        </h2>
      </header>

      <InventoryResult
        inventory={inventory}
        technical={technical}
      />
    </article>
  )
}