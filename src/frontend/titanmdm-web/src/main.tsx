import {
  StrictMode,
} from 'react'

import {
  createRoot,
} from 'react-dom/client'

import {
  BrowserRouter,
} from 'react-router-dom'

import {
  QueryClient,
  QueryClientProvider,
} from '@tanstack/react-query'

import App from './App'

import {
  ErrorBoundary,
} from './components/layout/ErrorBoundary'

import {
  AuthProvider,
} from './auth/AuthContext'

import {
  NotificationProvider,
} from './notifications/NotificationContext'

import {
  registerPwa,
} from './pwa/pwa'

import './index.css'

import './styles/titan-modules-a.css'
import './styles/titan-modules-b.css'
import './styles/titan-modules-c.css'
import './styles/titan-modules-d.css'
// Vidrio 3D en métricas y botones con el color del módulo (no aplica a Ponches).
import './styles/titan-glass-ui.css'

/*
 * ============================================================
 * TITANMDM QUERY CACHE
 * ============================================================
 *
 * El cache global evita volver a consultar endpoints costosos
 * cada vez que el usuario cambia de submódulo.
 *
 * Para Ponches esto es especialmente importante porque:
 *
 * Browser
 *   -> TitanMDM API
 *   -> Gateway Python
 *   -> BioTime / relojes biométricos
 *
 * staleTime:
 *   durante este tiempo los datos se consideran frescos.
 *
 * gcTime:
 *   mantiene el resultado en memoria aunque el componente
 *   haya sido desmontado.
 */

const queryClient =
  new QueryClient({
    defaultOptions: {
      queries: {
        staleTime:
          30_000,

        gcTime:
          10 * 60_000,

        retry:
          1,

        refetchOnWindowFocus:
          false,

        refetchOnReconnect:
          true,

        refetchOnMount:
          false,
      },

      mutations: {
        retry:
          0,
      },
    },
  })

registerPwa()

createRoot(
  document.getElementById(
    'root',
  )!,
).render(
  <StrictMode>
    <ErrorBoundary variant="app">
    <QueryClientProvider
      client={
        queryClient
      }
    >
      <BrowserRouter>
        <AuthProvider>
          <NotificationProvider>
            <App />
          </NotificationProvider>
        </AuthProvider>
      </BrowserRouter>
    </QueryClientProvider>
    </ErrorBoundary>
  </StrictMode>,
)