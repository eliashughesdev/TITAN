import { describe, expect, it } from 'vitest'

import { MODE_POSES } from '../../components/titan3d/titanPoses'
import type { TitanAnimationState } from '../context/TitanAssistantContext'
import { stageModeFor } from './titanStageMode'

const ALL: TitanAnimationState[] = [
  'idle', 'walking', 'running', 'prepare-takeoff', 'takeoff', 'flying',
  'landing', 'pointing', 'thinking', 'talking', 'success', 'warning',
  'error', 'looking', 'following', 'hiding', 'peeking', 'sleeping',
]

describe('stageModeFor', () => {
  it('cada estado del asistente tiene una pose 3D definida', () => {
    for (const animation of ALL) {
      expect(MODE_POSES[stageModeFor(animation)], animation).toBeDefined()
    }
  })

  it('conserva los gestos expresivos', () => {
    expect(stageModeFor('thinking')).toBe('thinking')
    expect(stageModeFor('looking')).toBe('thinking')
    expect(stageModeFor('talking')).toBe('talking')
    expect(stageModeFor('pointing')).toBe('pointing')
    expect(stageModeFor('warning')).toBe('warning')
    expect(stageModeFor('hiding')).toBe('sleeping')
    expect(stageModeFor('walking')).toBe('idle')
  })
})
