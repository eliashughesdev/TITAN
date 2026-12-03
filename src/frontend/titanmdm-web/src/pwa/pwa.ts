import { useEffect, useState } from 'react'

/*
 * PWA de TitanMDM: registro del Service Worker y aviso de instalación.
 *
 * El Service Worker solo existe en builds de producción (en desarrollo
 * interferiría con el HMR de Vite) y solo en contextos seguros: HTTPS o
 * localhost. Sobre http://IP:puerto los navegadores no lo permiten; ver
 * deploy/iis/README.md (sección PWA) para publicar con HTTPS interno.
 */

interface BeforeInstallPromptEvent extends Event {
  prompt: () => Promise<void>
  userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>
}

let deferredPrompt: BeforeInstallPromptEvent | null = null
const listeners = new Set<() => void>()

function notify() {
  for (const listener of listeners) {
    listener()
  }
}

export function registerPwa(): void {
  if (typeof window === 'undefined') {
    return
  }

  window.addEventListener('beforeinstallprompt', event => {
    // Se pospone el diálogo nativo para mostrarlo desde el botón "Instalar".
    event.preventDefault()
    deferredPrompt = event as BeforeInstallPromptEvent
    notify()
  })

  window.addEventListener('appinstalled', () => {
    deferredPrompt = null
    notify()
  })

  if (!import.meta.env.PROD || !('serviceWorker' in navigator) || !window.isSecureContext) {
    return
  }

  window.addEventListener('load', () => {
    navigator.serviceWorker
      .register('/sw.js', { scope: '/' })
      .catch(error => {
        console.warn('TitanMDM: no se pudo registrar el Service Worker.', error)
      })
  })
}

export function isStandalone(): boolean {
  return (
    window.matchMedia?.('(display-mode: standalone)').matches === true ||
    (navigator as Navigator & { standalone?: boolean }).standalone === true
  )
}

/** Disponible cuando el navegador ofrece instalar la aplicación. */
export function useInstallPrompt() {
  const [available, setAvailable] = useState(() => deferredPrompt !== null)

  useEffect(() => {
    const update = () => setAvailable(deferredPrompt !== null)

    listeners.add(update)

    return () => {
      listeners.delete(update)
    }
  }, [])

  const install = async () => {
    const prompt = deferredPrompt

    if (!prompt) {
      return
    }

    await prompt.prompt()
    await prompt.userChoice
    deferredPrompt = null
    notify()
  }

  return { available: available && !isStandalone(), install }
}
