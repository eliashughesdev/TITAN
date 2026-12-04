import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import type { Plugin } from 'vite'

import { injectCspMeta, isCspEnabled } from './csp.config.ts'
import { allowLargeUploads, type TimeoutServer } from './largeUploads.config.ts'

/*
 * Content-Security-Policy solo en el build de produccion (ver csp.config.ts).
 * El servidor de desarrollo no la recibe porque usa scripts inline (HMR).
 */
function titanCsp(): Plugin {
  return {
    name: 'titan-csp',
    apply: 'build',
    transformIndexHtml(html) {
      return isCspEnabled(process.env) ? injectCspMeta(html) : html
    },
  }
}

/*
 * Destino del API para el servidor de Vite (:3020). El navegador solo
 * habla con el mismo origen (/api y /hubs); Vite reenvía al API, igual
 * que IIS en producción. Se usa 127.0.0.1 y no "localhost" para evitar
 * que Node resuelva a IPv6 (::1) mientras el API escucha en IPv4.
 *
 *   TITAN_API_TARGET=http://172.21.20.14:8020 npm run dev
 */
const apiTarget =
  process.env.TITAN_API_TARGET?.trim() || 'http://127.0.0.1:8020'

/*
 * Nombres aceptados en la cabecera Host (Vite rechaza los desconocidos;
 * las IPs y localhost siempre se aceptan). Incluye la URL limpia que
 * publica IIS (deploy/Setup-TitanMDM-Https.ps1).
 *
 *   TITAN_ALLOWED_HOSTS=titanmdm.local,titanmdm.empresa.local
 */
const allowedHosts = (process.env.TITAN_ALLOWED_HOSTS ?? 'titanmdm.local,.ts.net')
  .split(',')
  .map(host => host.trim())
  .filter(Boolean)

/** Sin corte de 5 minutos para subidas grandes (preview y dev). */
function titanLargeUploads(): Plugin {
  return {
    name: 'titan-large-uploads',
    configurePreviewServer(server) {
      allowLargeUploads(server.httpServer as unknown as TimeoutServer)
    },
    configureServer(server) {
      allowLargeUploads(server.httpServer as unknown as TimeoutServer | null)
    },
  }
}

export default defineConfig({
  plugins: [react(), tailwindcss(), titanCsp(), titanLargeUploads()],

  build: {
    /*
     * Compatibilidad con iPhone/iPad con iOS 14+ y Android WebView antiguos
     * (terminales Honeywell): evita la pantalla en blanco por sintaxis
     * moderna que esos motores no interpretan.
     */
    target: ['es2020', 'safari14', 'chrome87', 'edge88', 'firefox78'],

    /*
     * Las paginas usan React.lazy (bundle inicial ~360 KB). El unico chunk
     * mayor a 500 KB es ExcelJS (~930 KB), que se descarga solo al exportar.
     */
    chunkSizeWarningLimit: 1000,
  },

  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    css: false,
  },

  server: {
    host: '0.0.0.0',
    port: 3020,
    strictPort: true,
    allowedHosts,

    proxy: {
      '/api': {
        target: apiTarget,
        changeOrigin: true,
        secure: false,
      },

      '/hubs': {
        target: apiTarget,
        changeOrigin: true,
        secure: false,
        ws: true,
      },
    },
  },

  preview: {
    host: '0.0.0.0',
    port: 3020,
    strictPort: true,
    allowedHosts,
  },
})