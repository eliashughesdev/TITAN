import { describe, expect, it } from 'vitest'

import { heroPoint } from './stageLayout'

describe('stageLayout', () => {
  it('el punto de presentación queda dentro de la pantalla', () => {
    for (const [w, h] of [[1440, 900], [390, 844], [1920, 1080]]) {
      const point = heroPoint(w, h)

      expect(point.x).toBeGreaterThan(0)
      expect(point.x).toBeLessThan(w)
      expect(point.y - point.height).toBeGreaterThan(0)
      expect(point.y).toBeLessThan(h)
    }
  })
})
