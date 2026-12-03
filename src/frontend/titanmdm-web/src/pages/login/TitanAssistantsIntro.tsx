import { useEffect, useRef, useState } from 'react'
import { motion } from 'motion/react'

import { TitanAvatarCanvas } from '../../assistant/components/TitanAvatarCanvas'
import { FIORELLA_SPRITES } from './introAssets'
import { heroPoint, isNarrowStage } from './titan3d/stageLayout'

import '../../assistant/styles/titan-assistant.css'
import './TitanAssistantsIntro.css'

/*
 * Presentación de los asistentes virtuales tras un login correcto.
 * Titan ya está en escena (lo dibuja el canvas 3D, o el avatar 2D
 * como respaldo) y Fiorella entra caminando desde la derecha.
 */

interface TitanAssistantsIntroProps {
  leaving: boolean
  /** true: Titan lo dibuja el escenario 3D; false: avatar 2D. */
  titanIn3D: boolean
  reducedMotion: boolean
  durationMs: number
  onSkip: () => void
}

function useViewport() {
  const [size, setSize] = useState(() => ({
    width: window.innerWidth,
    height: window.innerHeight,
  }))

  useEffect(() => {
    const onResize = () =>
      setSize({
        width: window.innerWidth,
        height: window.innerHeight,
      })

    window.addEventListener('resize', onResize)

    return () => window.removeEventListener('resize', onResize)
  }, [])

  return size
}

export function TitanAssistantsIntro({
  leaving,
  titanIn3D,
  reducedMotion,
  durationMs,
  onSkip,
}: TitanAssistantsIntroProps) {
  const { width, height } = useViewport()
  const [fiorellaArrived, setFiorellaArrived] = useState(reducedMotion)
  const skipRef = useRef<HTMLButtonElement>(null)

  const narrow = isNarrowStage(width)
  const titan = heroPoint(width, height)
  const fiorellaX = width * (narrow ? 0.73 : 0.64)
  const fiorellaHeight = titan.height * 0.98
  const bubbleBottom = height - titan.y + titan.height * 1.02

  useEffect(() => {
    skipRef.current?.focus({ preventScroll: true })
  }, [])

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onSkip()
      }
    }

    window.addEventListener('keydown', onKey)

    return () => window.removeEventListener('keydown', onKey)
  }, [onSkip])

  const enter = reducedMotion
    ? { duration: 0 }
    : { type: 'spring' as const, stiffness: 120, damping: 18 }

  return (
    <motion.div
      className="titan-intro"
      initial={{ opacity: 0 }}
      animate={{ opacity: leaving ? 0 : 1 }}
      transition={{ duration: reducedMotion ? 0 : 0.35 }}
    >
      <header className="titan-intro__heading">
        <h2>Tus asistentes en TitanMDM</h2>
        <p>Los encontrarás dentro de la consola cuando los necesites.</p>
      </header>

      {!titanIn3D && (
        <div
          className="titan-intro__titan-2d"
          style={{
            left: titan.x,
            top: titan.y - titan.height,
            width: titan.height * 0.75,
            height: titan.height,
          }}
          aria-hidden="true"
        >
          <TitanAvatarCanvas
            animation="talking"
            followPointer={false}
            reducedMotion={reducedMotion}
          />
        </div>
      )}

      <motion.div
        className="titan-intro__bubble titan-intro__bubble--titan"
        style={{ left: titan.x, bottom: bubbleBottom }}
        initial={{ opacity: 0, y: 12, scale: 0.96 }}
        animate={{ opacity: 1, y: 0, scale: 1 }}
        transition={{ ...enter, delay: reducedMotion ? 0 : 0.15 }}
      >
        <strong>Titan</strong>
        <span>
          Te acompaño en toda la consola: dispositivos, políticas,
          reportes y soporte remoto.
        </span>
      </motion.div>

      <motion.img
        className="titan-intro__fiorella"
        src={fiorellaArrived ? FIORELLA_SPRITES.idle : FIORELLA_SPRITES.walk}
        alt=""
        aria-hidden="true"
        draggable={false}
        style={{
          left: fiorellaX,
          top: titan.y - fiorellaHeight,
          height: fiorellaHeight,
        }}
        initial={
          reducedMotion
            ? false
            : { x: width * 0.45, opacity: 0 }
        }
        animate={{ x: 0, opacity: 1 }}
        transition={
          reducedMotion
            ? { duration: 0 }
            : { duration: 0.9, delay: 0.45, ease: [0.22, 1, 0.36, 1] }
        }
        onAnimationComplete={() => setFiorellaArrived(true)}
      />

      <motion.div
        className="titan-intro__bubble titan-intro__bubble--fiorella"
        style={{ left: fiorellaX, bottom: bubbleBottom }}
        initial={{ opacity: 0, y: 12, scale: 0.96 }}
        animate={{ opacity: fiorellaArrived ? 1 : 0, y: fiorellaArrived ? 0 : 12, scale: fiorellaArrived ? 1 : 0.96 }}
        transition={enter}
      >
        <strong>Fiorella</strong>
        <span>
          Yo te ayudo con Ponches: asistencia, colaboradores y
          relojes biométricos.
        </span>
      </motion.div>

      <p className="titan-intro__sr" aria-live="polite">
        Acceso autorizado. Titan te acompaña en toda la consola y
        Fiorella te ayuda con el módulo de Ponches.
      </p>

      <footer className="titan-intro__footer">
        <div className="titan-intro__progress" aria-hidden="true">
          <span
            style={{
              animationDuration: `${durationMs}ms`,
            }}
          />
        </div>

        <button
          ref={skipRef}
          type="button"
          className="titan-intro__skip"
          onClick={onSkip}
        >
          Ir a la consola
        </button>
      </footer>
    </motion.div>
  )
}
