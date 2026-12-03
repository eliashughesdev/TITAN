import {
  Suspense,
  lazy,
  useCallback,
  useEffect,
  useRef,
  useState,
  type FormEvent,
} from 'react'

import { loginErrorMessage } from '../auth/loginErrors'

import {
  Navigate,
  useLocation,
  useNavigate,
} from 'react-router-dom'

import {
  Eye,
  EyeOff,
  LockKeyhole,
  Monitor,
  ShieldCheck,
  Smartphone,
} from 'lucide-react'

import { useAuth } from '../auth/AuthContext'
import { TitanLogo } from '../components/brand/TitanLogo'

import {
  TitanLoginRobot,
  type TitanLoginRobotMode,
} from './login/TitanLoginRobot'
import { TitanAssistantsIntro } from './login/TitanAssistantsIntro'
import { preloadIntroAssets } from './login/introAssets'
import { getMessage } from './login/titanLoginMessages'
import {
  prefersReducedMotion,
  supportsWebGL,
} from './login/titan3d/stageLayout'
import type { TitanStageMode } from './login/titan3d/titanPoses'

import './LoginPage.css'

// three.js solo se descarga si el equipo puede usar el escenario 3D.
const TitanLoginStage = lazy(
  () => import('./login/titan3d/TitanLoginStage'),
)

interface LocationState {
  from?: string
}

type IntroPhase = 'none' | 'intro' | 'leaving'

/*
 * Secuencia tras un login correcto (se reproduce siempre):
 *  success  -> Titan celebra sobre la tarjeta
 *  launch   -> se agacha, salta por encima del formulario y vuela al centro
 *  intro    -> Fiorella entra y ambos se presentan
 *  leaving  -> fundido y navegación a la consola
 * "Ir a la consola" o Escape la saltan en cualquier momento.
 */
const TIMELINE = {
  success: 700,
  launch: 1750,
  intro: 4300,
  leave: 380,
} as const

const REDUCED_TIMELINE = {
  success: 250,
  launch: 0,
  intro: 3200,
  leave: 0,
} as const

const DEBUG_MODES: readonly TitanStageMode[] = [
  'idle',
  'email',
  'password',
  'authenticating',
  'error',
  'success',
  'launch',
  'intro',
]

/** Solo en desarrollo: ?titanMode=password fija la pose para revisarla. */
function readDebugMode(search: string): TitanStageMode | null {
  if (!import.meta.env.DEV) {
    return null
  }

  const value = new URLSearchParams(search).get('titanMode')

  return DEBUG_MODES.find(mode => mode === value) ?? null
}

export function LoginPage() {
  const {
    login,
    isAuthenticated,
  } = useAuth()

  const navigate = useNavigate()
  const location = useLocation()

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [error, setError] = useState('')
  const [isSubmitting, setIsSubmitting] = useState(false)

  const [robotMode, setRobotMode] =
    useState<TitanLoginRobotMode>('idle')

  const [transitionPhase, setTransitionPhase] = useState(false)
  const [postLoginAnimation, setPostLoginAnimation] = useState(false)
  const [introPhase, setIntroPhase] = useState<IntroPhase>('none')

  const [reducedMotion] = useState(prefersReducedMotion)
  const [use3D, setUse3D] = useState(
    () => !reducedMotion && supportsWebGL(),
  )

  const anchorRef = useRef<HTMLDivElement>(null)
  const timers = useRef<number[]>([])

  const debugMode = readDebugMode(location.search)

  const redirectTo =
    (location.state as LocationState | null)?.from || '/'

  useEffect(() => {
    document.title = 'Iniciar sesión | TitanMDM'
    preloadIntroAssets()
  }, [])

  useEffect(
    () => () => {
      timers.current.forEach(id => window.clearTimeout(id))
      timers.current = []
    },
    [],
  )

  const schedule = useCallback((ms: number, fn: () => void) => {
    timers.current.push(window.setTimeout(fn, ms))
  }, [])

  const goToConsole = useCallback(() => {
    timers.current.forEach(id => window.clearTimeout(id))
    timers.current = []

    navigate(redirectTo, { replace: true })
  }, [navigate, redirectTo])

  const handleStageUnavailable = useCallback(() => {
    setUse3D(false)
  }, [])

  if (isAuthenticated && !postLoginAnimation) {
    return <Navigate to={redirectTo} replace />
  }

  function backToIdle() {
    if (!isSubmitting && !transitionPhase) {
      setRobotMode('idle')
    }
  }

  function playAccessSequence() {
    const t = reducedMotion ? REDUCED_TIMELINE : TIMELINE

    setPostLoginAnimation(true)
    setRobotMode('success')

    let at = t.success

    schedule(at, () => {
      setTransitionPhase(true)
      setRobotMode('launch')
    })

    at += t.launch
    schedule(at, () => setIntroPhase('intro'))

    at += t.intro
    schedule(at, () => setIntroPhase('leaving'))

    at += t.leave
    schedule(at, () => navigate(redirectTo, { replace: true }))
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()

    setError('')

    const normalizedEmail = email.trim().toLowerCase()

    if (!normalizedEmail || !password) {
      setError('Ingresa tu correo electrónico y contraseña.')
      setRobotMode('error')

      schedule(1300, () => {
        setRobotMode(current => (current === 'error' ? 'idle' : current))
      })

      return
    }

    setIsSubmitting(true)
    setRobotMode('authenticating')

    try {
      await login({
        email: normalizedEmail,
        password,
      })

      playAccessSequence()
    } catch (requestError) {
      setError(loginErrorMessage(requestError))
      setIsSubmitting(false)
      setRobotMode('error')

      schedule(1800, () => {
        setRobotMode(current => (current === 'error' ? 'idle' : current))
      })
    }
  }

  const stageMode: TitanStageMode =
    debugMode ?? (introPhase === 'none' ? robotMode : 'intro')

  const debugIntro = debugMode === 'intro'
  const introVisible = debugIntro || introPhase !== 'none'
  const veilVisible = debugIntro || transitionPhase
  const introTimeline = reducedMotion ? REDUCED_TIMELINE : TIMELINE
  const locked = isSubmitting || transitionPhase

  return (
    <main
      className={`login-page ${transitionPhase ? 'login-page--transitioning' : ''}`}
    >
      <section className="login-brand">
        <div className="login-brand__content">
          <div className="brand">
            <div className="brand__mark">
              <TitanLogo size={44} />
            </div>

            <div>
              <strong>TitanMDM</strong>
              <span>Enterprise</span>
            </div>
          </div>

          <div className="login-brand__hero">
            <span className="eyebrow">Unified Endpoint Management</span>

            <h1>
              Control empresarial.
              <br />
              Seguridad centralizada.
            </h1>

            <p>
              Administra dispositivos Android y Windows
              desde una plataforma segura, centralizada
              y preparada para crecer.
            </p>

            <div className="platforms">
              <div>
                <Smartphone size={20} />
                Android
              </div>

              <div>
                <Monitor size={20} />
                Windows
              </div>

              <div>
                <ShieldCheck size={20} />
                Seguridad
              </div>
            </div>
          </div>

          <div className="login-brand__footer">TitanMDM Enterprise</div>
        </div>
      </section>

      <section className="login-panel">
        <div className="login-scene">
          <div
            className={`login-card-scene ${use3D ? 'login-card-scene--3d' : ''}`}
          >
            {use3D ? (
              <>
                <div
                  ref={anchorRef}
                  className="login-titan-anchor"
                  aria-hidden="true"
                />
                <div className="login-titan-message" aria-hidden="true">
                  {getMessage(robotMode, showPassword)}
                </div>
              </>
            ) : (
              <TitanLoginRobot
                mode={robotMode}
                emailValue={email}
                showPassword={showPassword}
              />
            )}

            <div
              className={`login-card ${robotMode === 'authenticating' ? 'login-card--scanning' : ''}`}
            >
              <div className="login-card__mobile-brand">
                <div className="brand__mark">
                  <TitanLogo size={40} />
                </div>

                <div>
                  <strong>TitanMDM</strong>
                  <span>Enterprise</span>
                </div>
              </div>

              <div className="login-card__heading">
                <div className="login-icon">
                  <LockKeyhole size={23} />
                </div>

                <h2>Bienvenido</h2>

                <p>Ingresa tus credenciales para acceder a la consola.</p>
              </div>

              <form onSubmit={handleSubmit} className="login-form">
                <label>
                  Correo electrónico

                  <input
                    type="email"
                    value={email}
                    autoComplete="username"
                    placeholder="usuario@empresa.com"
                    disabled={locked}
                    onFocus={() => setRobotMode('email')}
                    onBlur={backToIdle}
                    onChange={event => setEmail(event.target.value)}
                  />
                </label>

                <label>
                  Contraseña

                  <div className="password-field">
                    <input
                      type={showPassword ? 'text' : 'password'}
                      value={password}
                      autoComplete="current-password"
                      placeholder="Ingresa tu contraseña"
                      disabled={locked}
                      onFocus={() => setRobotMode('password')}
                      onBlur={backToIdle}
                      onChange={event => setPassword(event.target.value)}
                    />

                    <button
                      type="button"
                      className="password-toggle"
                      aria-label={showPassword ? 'Ocultar contraseña' : 'Mostrar contraseña'}
                      disabled={locked}
                      onClick={() => {
                        setShowPassword(current => !current)
                        setRobotMode('password')
                      }}
                    >
                      {showPassword ? <EyeOff size={19} /> : <Eye size={19} />}
                    </button>
                  </div>
                </label>

                {error && (
                  <div className="login-error" role="alert">
                    {error}
                  </div>
                )}

                <button
                  type="submit"
                  className="login-submit"
                  disabled={locked}
                >
                  {isSubmitting ? 'Verificando...' : 'Iniciar sesión'}
                </button>
              </form>

              <a
                href="/api/auth/entra/start"
                className="login-submit"
                style={{
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  marginTop: 12,
                  textDecoration: 'none',
                }}
              >
                Iniciar sesión con Microsoft
              </a>

              <div className="login-security">
                <ShieldCheck size={17} />
                <span>Acceso protegido por TitanMDM Security</span>
              </div>

              <a href="/instalar" className="login-install-link">
                Instalar la app en este dispositivo y su certificado
              </a>
            </div>
          </div>
        </div>
      </section>

      <div
        className={`login-veil ${veilVisible ? 'login-veil--visible' : ''}`}
        aria-hidden="true"
      />

      {use3D && (
        <Suspense fallback={null}>
          <TitanLoginStage
            mode={stageMode}
            emailLength={email.length}
            showPassword={showPassword}
            reducedMotion={reducedMotion}
            anchorRef={anchorRef}
            onUnavailable={handleStageUnavailable}
          />
        </Suspense>
      )}

      {introVisible && (
        <TitanAssistantsIntro
          leaving={introPhase === 'leaving'}
          titanIn3D={use3D}
          reducedMotion={reducedMotion}
          durationMs={introTimeline.intro}
          onSkip={goToConsole}
        />
      )}
    </main>
  )
}
