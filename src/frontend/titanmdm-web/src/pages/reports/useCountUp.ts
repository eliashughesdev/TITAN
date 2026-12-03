import { useEffect, useRef, useState } from 'react'

function prefersReducedMotion() {
  return (
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches
  )
}

/**
 * Animación de conteo para indicadores (0 → valor). Con movimiento
 * reducido, en pruebas o sin requestAnimationFrame muestra el valor
 * final de inmediato.
 */
export function useCountUp(target: number, durationMs = 900): number {
  const [value, setValue] = useState(() =>
    prefersReducedMotion() || typeof requestAnimationFrame !== 'function'
      ? target
      : 0,
  )
  const from = useRef(value)

  useEffect(() => {
    if (prefersReducedMotion() || typeof requestAnimationFrame !== 'function') {
      from.current = target
      const id = setTimeout(() => setValue(target), 0)
      return () => clearTimeout(id)
    }

    const start = performance.now()
    const initial = from.current
    let frame = 0

    const step = (now: number) => {
      const progress = Math.min(1, (now - start) / durationMs)
      const eased = 1 - Math.pow(1 - progress, 3)
      const next = initial + (target - initial) * eased

      setValue(Number.isInteger(target) ? Math.round(next) : Math.round(next * 10) / 10)

      if (progress < 1) {
        frame = requestAnimationFrame(step)
      } else {
        from.current = target
      }
    }

    frame = requestAnimationFrame(step)

    return () => cancelAnimationFrame(frame)
  }, [target, durationMs])

  return value
}
