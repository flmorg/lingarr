import { describe, expect, it } from 'vitest'
import { formatCueTime } from '@/utils/cueTime'

describe('formatCueTime', () => {
    it('formats milliseconds as an SRT timestamp', () => {
        expect(formatCueTime(723120)).toBe('00:12:03,120')
    })

    it('formats zero', () => {
        expect(formatCueTime(0)).toBe('00:00:00,000')
    })

    it('formats hours', () => {
        expect(formatCueTime(3661005)).toBe('01:01:01,005')
    })
})
