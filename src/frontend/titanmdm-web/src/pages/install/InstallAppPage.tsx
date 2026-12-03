import { useEffect } from 'react'
import { Link } from 'react-router-dom'

import { InstallGuide } from '../../pwa/InstallGuide'

import '../../pwa/InstallGuide.css'

/*
 * Página pública (sin sesión) para instalar el certificado y la
 * aplicación desde cualquier dirección: IP local, Tailscale o nombre.
 */
export function InstallAppPage() {
  useEffect(() => {
    document.title = 'Instalar TitanMDM'
  }, [])

  return (
    <main className="install-page">
      <div className="install-page__card">
        <div className="install-page__brand">
          <img src="/icons/icon-192-v2.png" alt="" />

          <div>
            <h1>Instalar TitanMDM</h1>
            <p>Certificado de seguridad y aplicación para teléfono, tablet o PC.</p>
          </div>
        </div>

        <InstallGuide />

        <Link className="install-page__back" to="/login">
          ← Ir a iniciar sesión
        </Link>
      </div>
    </main>
  )
}
