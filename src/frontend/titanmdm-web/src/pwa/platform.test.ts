import { describe, expect, it } from 'vitest'

import { detectPlatform, isIosSafari } from './platform'

const IPHONE =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1'
const IPAD_DESKTOP_MODE =
  'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15'
const CHROME_IOS =
  'Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/126.0 Mobile/15E148 Safari/604.1'
const HONEYWELL =
  'Mozilla/5.0 (Linux; Android 11; CT40) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36'
const WINDOWS =
  'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36 Edg/126.0'

describe('detectPlatform', () => {
  it('detecta iPhone', () => {
    expect(detectPlatform(IPHONE, 'iPhone', 5)).toBe('ios')
  })

  it('detecta iPad en modo escritorio (se presenta como Mac táctil)', () => {
    expect(detectPlatform(IPAD_DESKTOP_MODE, 'MacIntel', 5)).toBe('ios')
  })

  it('un Mac real no es iOS', () => {
    expect(detectPlatform(IPAD_DESKTOP_MODE, 'MacIntel', 0)).toBe('other')
  })

  it('detecta Android (terminales Honeywell)', () => {
    expect(detectPlatform(HONEYWELL, 'Linux armv8l', 5)).toBe('android')
  })

  it('detecta Windows', () => {
    expect(detectPlatform(WINDOWS, 'Win32', 0)).toBe('windows')
  })
})

describe('isIosSafari', () => {
  it('distingue Safari de Chrome en iOS', () => {
    expect(isIosSafari(IPHONE)).toBe(true)
    expect(isIosSafari(CHROME_IOS)).toBe(false)
  })
})
