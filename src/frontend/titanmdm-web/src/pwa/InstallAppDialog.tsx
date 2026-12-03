import { X } from 'lucide-react'
import { useEffect } from 'react'
import { createPortal } from 'react-dom'

import { InstallGuide } from './InstallGuide'

import './InstallGuide.css'

interface InstallAppDialogProps {
  open: boolean
  onClose: () => void
}

/* Modal con la guía de instalación: no navega a ninguna URL. */
export function InstallAppDialog({ open, onClose }: InstallAppDialogProps) {
  useEffect(() => {
    if (!open) {
      return
    }

    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose()
    }

    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [open, onClose])

  if (!open) {
    return null
  }

  return createPortal(
    <div
      className="install-dialog__backdrop"
      onClick={event => {
        if (event.target === event.currentTarget) onClose()
      }}
    >
      <div
        className="install-dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="install-dialog-title"
      >
        <header className="install-dialog__header">
          <h2 id="install-dialog-title">Instalar TitanMDM</h2>

          <button
            type="button"
            className="install-dialog__close"
            aria-label="Cerrar"
            onClick={onClose}
          >
            <X size={18} />
          </button>
        </header>

        <InstallGuide />
      </div>
    </div>,
    document.body,
  )
}
