import { useId } from 'react'

/*
 * Marca TitanMDM: escudo de cobalto con monograma "T" plateado.
 * La línea cian bajo la barra de la T es el visor de Titan, el
 * mismo LED que usa el robot, para que marca y personaje se lean
 * como un solo sistema.
 */

interface TitanLogoProps {
  size?: number
  className?: string
  /** Si se indica, el logo deja de ser decorativo y se anuncia. */
  title?: string
}

export function TitanLogo({
  size = 40,
  className,
  title,
}: TitanLogoProps) {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '')
  const id = (name: string) => `titan-logo-${name}-${uid}`

  return (
    <svg
      className={className}
      width={size}
      height={size}
      viewBox="0 0 48 48"
      role={title ? 'img' : undefined}
      aria-hidden={title ? undefined : true}
      aria-label={title}
    >
      <defs>
        <linearGradient id={id('shield')} x1="10" y1="2" x2="38" y2="46" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#5b8cff" />
          <stop offset=".45" stopColor="#2453d6" />
          <stop offset="1" stopColor="#0a1f5c" />
        </linearGradient>
        <linearGradient id={id('rim')} x1="6" y1="3" x2="42" y2="45" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#ffffff" stopOpacity=".85" />
          <stop offset=".5" stopColor="#9ec0ff" stopOpacity=".35" />
          <stop offset="1" stopColor="#ffffff" stopOpacity=".1" />
        </linearGradient>
        <linearGradient id={id('metal')} x1="14" y1="13" x2="34" y2="38" gradientUnits="userSpaceOnUse">
          <stop offset="0" stopColor="#ffffff" />
          <stop offset=".4" stopColor="#e3e9f2" />
          <stop offset="1" stopColor="#9aa8bd" />
        </linearGradient>
      </defs>

      <path
        d="M24 2.5 42.5 9.6V23.6c0 10.4-7.4 18.3-18.5 21.9C12.9 41.9 5.5 34 5.5 23.6V9.6Z"
        fill={`url(#${id('shield')})`}
      />
      <path
        d="M24 2.5 42.5 9.6V23.6c0 10.4-7.4 18.3-18.5 21.9C12.9 41.9 5.5 34 5.5 23.6V9.6Z"
        fill="none"
        stroke={`url(#${id('rim')})`}
        strokeWidth="1.4"
      />
      <path
        d="M24 6.2 39 12v11.6c0 8.4-5.9 14.9-15 18.1-9.1-3.2-15-9.7-15-18.1V12Z"
        fill="#0a1f5c"
        opacity=".28"
      />

      {/* Monograma T */}
      <path
        d="M13 13.5h22l-2.2 5.4H27.2V36.5L24 39.2l-3.2-2.7V18.9h-5.6Z"
        fill={`url(#${id('metal')})`}
      />
      <rect x="16.2" y="20.6" width="15.6" height="2.1" rx="1.05" fill="#5cc8ff" />
    </svg>
  )
}
