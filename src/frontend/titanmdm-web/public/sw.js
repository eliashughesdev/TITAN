/*
 * TitanMDM - Service Worker (PWA).
 *
 * Reglas de seguridad:
 *   - NUNCA intercepta /api/*, /hubs/* (SignalR / WebSockets), peticiones
 *     que no sean GET ni otros orígenes: van siempre directo a la red, sin
 *     caché, para no servir datos ni tokens viejos.
 *   - Navegación: red primero; sin red, se muestra el shell en caché.
 *   - /assets/* (nombres con hash de Vite, inmutables): caché primero.
 *
 * Para publicar una versión nueva basta con desplegar el build: index.html
 * se pide a la red en cada navegación y los assets cambian de nombre.
 */
const VERSION = 'titanmdm-v3'
const SHELL_CACHE = `${VERSION}-shell`
const ASSET_CACHE = `${VERSION}-assets`

const SHELL = [
  '/',
  '/manifest.webmanifest',
  '/icons/icon-192-v2.png',
  '/icons/icon-512-v2.png',
]

self.addEventListener('install', event => {
  event.waitUntil(
    caches.open(SHELL_CACHE)
      .then(cache => cache.addAll(SHELL))
      .then(() => self.skipWaiting()),
  )
})

self.addEventListener('activate', event => {
  event.waitUntil(
    caches.keys()
      .then(keys =>
        Promise.all(
          keys
            .filter(key => !key.startsWith(VERSION))
            .map(key => caches.delete(key)),
        ),
      )
      .then(() => self.clients.claim()),
  )
})

function isBypassed(request, url) {
  return (
    request.method !== 'GET' ||
    url.origin !== self.location.origin ||
    url.pathname.startsWith('/api/') ||
    url.pathname.startsWith('/hubs/') ||
    request.headers.get('upgrade') === 'websocket' ||
    request.headers.has('authorization')
  )
}

self.addEventListener('fetch', event => {
  const { request } = event
  const url = new URL(request.url)

  if (isBypassed(request, url)) {
    return
  }

  if (request.mode === 'navigate') {
    event.respondWith(
      fetch(request)
        .then(response => {
          if (response.ok) {
            const copy = response.clone()
            caches.open(SHELL_CACHE).then(cache => cache.put('/', copy))
          }
          return response
        })
        .catch(() =>
          caches.match('/').then(cached => cached ?? Response.error()),
        ),
    )
    return
  }

  if (url.pathname.startsWith('/assets/')) {
    event.respondWith(
      caches.match(request).then(
        cached =>
          cached ??
          fetch(request).then(response => {
            if (response.ok) {
              const copy = response.clone()
              caches.open(ASSET_CACHE).then(cache => cache.put(request, copy))
            }
            return response
          }),
      ),
    )
  }
})
