import {
  Download,
  MonitorDown,
  MoreVertical,
  PlusSquare,
  Share,
  ShieldCheck,
} from 'lucide-react'

import { useEffect, useState } from 'react'

import apiClient from '../api/apiClient'

import { detectPlatform, isIosSafari, type DevicePlatform } from './platform'
import { isStandalone, useInstallPrompt } from './pwa'

import './InstallGuide.css'

interface RootCaInfo {
  available: boolean
  sha256?: string
  notAfterUtc?: string
  httpsUrls?: string[]
}

const TABS: { id: Exclude<DevicePlatform, 'other'>; label: string }[] = [
  { id: 'ios', label: 'iPhone / iPad' },
  { id: 'android', label: 'Android' },
  { id: 'windows', label: 'Windows' },
]

/* Ruta del API (mismo origen): funciona por IP, Tailscale, nombre o :3020. */
export const ROOT_CA_URL = '/api/pwa/root-ca'

/*
 * Guía de instalación de TitanMDM como aplicación (PWA) y de la CA
 * interna. Nunca navega a una URL vacía: en iOS solo muestra los pasos de
 * Safari; el botón nativo aparece cuando el navegador lo ofrece.
 */
export function InstallGuide() {
  const detected = detectPlatform()
  const [tab, setTab] = useState<Exclude<DevicePlatform, 'other'>>(
    detected === 'other' ? 'windows' : detected,
  )
  const [info, setInfo] = useState<RootCaInfo | null>(null)
  const prompt = useInstallPrompt()
  const standalone = isStandalone()
  const secure = window.isSecureContext

  useEffect(() => {
    let active = true

    apiClient
      .get<RootCaInfo>('/pwa/root-ca/info')
      .then(response => {
        if (active) setInfo(response.data)
      })
      .catch(() => {
        if (active) setInfo({ available: false })
      })

    return () => {
      active = false
    }
  }, [])

  const httpsUrls = info?.httpsUrls ?? []

  return (
    <div className="install-guide">
      {standalone ? (
        <p className="install-guide__status install-guide__status--ok">
          TitanMDM ya está instalado y abierto como aplicación.
        </p>
      ) : prompt.available ? (
        <button
          type="button"
          className="install-guide__primary"
          onClick={() => void prompt.install()}
        >
          <MonitorDown size={18} aria-hidden="true" />
          Instalar TitanMDM ahora
        </button>
      ) : null}

      {!secure && !standalone && (
        <div className="install-guide__notice">
          <strong>Está usando una dirección sin HTTPS.</strong>{' '}
          Android y Windows solo permiten instalar la aplicación desde una dirección segura.
          {httpsUrls.length > 0 && (
            <>
              {' '}Abra una de estas:
              <ul>
                {httpsUrls.map(url => (
                  <li key={url}>
                    <a href={url}>{url}</a>
                  </li>
                ))}
              </ul>
            </>
          )}
        </div>
      )}

      <div className="install-guide__tabs" role="tablist" aria-label="Dispositivo">
        {TABS.map(item => (
          <button
            key={item.id}
            type="button"
            role="tab"
            aria-selected={tab === item.id}
            className={
              'install-guide__tab' + (tab === item.id ? ' install-guide__tab--active' : '')
            }
            onClick={() => setTab(item.id)}
          >
            {item.label}
            {item.id === detected && <small> (este equipo)</small>}
          </button>
        ))}
      </div>

      <section className="install-guide__panel" role="tabpanel">
        <h3>
          <ShieldCheck size={16} aria-hidden="true" />
          Paso 1 · Certificado de seguridad (una sola vez)
        </h3>

        {info?.available ? (
          <>
            <a
              className="install-guide__download"
              href={ROOT_CA_URL}
              // En iOS sin "download": Safari reconoce el perfil y ofrece instalarlo.
              {...(tab === 'ios' ? {} : { download: 'TitanMDM-RootCA.cer' })}
            >
              <Download size={16} aria-hidden="true" />
              Descargar certificado TitanMDM
            </a>

            {info.sha256 && (
              <p className="install-guide__hash">
                Huella SHA-256: <code>{info.sha256}</code>
              </p>
            )}
          </>
        ) : (
          <p className="install-guide__muted">
            {info === null
              ? 'Consultando el certificado…'
              : 'El servidor todavía no publica el certificado. Avise a TI.'}
          </p>
        )}

        <CertificateSteps platform={tab} />

        <h3>
          <PlusSquare size={16} aria-hidden="true" />
          Paso 2 · Instalar la aplicación
        </h3>

        <AppSteps platform={tab} />
      </section>
    </div>
  )
}

function CertificateSteps({ platform }: { platform: Exclude<DevicePlatform, 'other'> }) {
  if (platform === 'ios') {
    return (
      <ol className="install-guide__steps">
        <li>Abra esta página en <strong>Safari</strong>{!isIosSafari() && ' (no en Chrome)'} y toque <em>Descargar certificado</em>; elija <em>Permitir</em>.</li>
        <li><strong>Ajustes</strong> → <em>Perfil descargado</em> → <em>Instalar</em> (pedirá el código del iPhone).</li>
        <li><strong>Ajustes → General → Información → Ajustes de confianza de certificados</strong> → active <em>TitanMDM Root CA</em>.</li>
      </ol>
    )
  }

  if (platform === 'android') {
    return (
      <ol className="install-guide__steps">
        <li>Toque <em>Descargar certificado</em> en Chrome.</li>
        <li><strong>Ajustes → Seguridad y privacidad → Más ajustes de seguridad → Cifrado y credenciales → Instalar un certificado → Certificado de CA</strong>.</li>
        <li><em>Instalar de todos modos</em> y elija <code>TitanMDM-RootCA.cer</code> en Descargas.</li>
      </ol>
    )
  }

  return (
    <ol className="install-guide__steps">
      <li>Descargue y abra el archivo → <em>Instalar certificado</em>.</li>
      <li><em>Equipo local</em> → <em>Colocar todos los certificados en el siguiente almacén</em> → <strong>Entidades de certificación raíz de confianza</strong>.</li>
      <li>Cierre y vuelva a abrir el navegador. (En equipos del dominio, TI puede distribuirlo por GPO.)</li>
    </ol>
  )
}

function AppSteps({ platform }: { platform: Exclude<DevicePlatform, 'other'> }) {
  if (platform === 'ios') {
    return (
      <ol className="install-guide__steps install-guide__steps--visual">
        <li>
          <span className="install-guide__icon"><Share size={18} aria-hidden="true" /></span>
          Toque el botón <strong>Compartir</strong> de Safari (abajo en iPhone, arriba en iPad).
        </li>
        <li>
          <span className="install-guide__icon"><PlusSquare size={18} aria-hidden="true" /></span>
          Seleccione <strong>Agregar a pantalla de inicio</strong> y luego <em>Agregar</em>.
        </li>
      </ol>
    )
  }

  if (platform === 'android') {
    return (
      <ol className="install-guide__steps install-guide__steps--visual">
        <li>
          <span className="install-guide__icon"><MonitorDown size={18} aria-hidden="true" /></span>
          Si aparece el botón <strong>Instalar TitanMDM ahora</strong>, tóquelo.
        </li>
        <li>
          <span className="install-guide__icon"><MoreVertical size={18} aria-hidden="true" /></span>
          Si no, menú <strong>⋮</strong> de Chrome o Edge → <strong>Instalar aplicación</strong> (o <em>Agregar a pantalla principal</em>).
        </li>
      </ol>
    )
  }

  return (
    <ol className="install-guide__steps install-guide__steps--visual">
      <li>
        <span className="install-guide__icon"><MonitorDown size={18} aria-hidden="true" /></span>
        Use <strong>Instalar TitanMDM ahora</strong> o el ícono de instalar en la barra de direcciones de Edge/Chrome.
      </li>
    </ol>
  )
}
