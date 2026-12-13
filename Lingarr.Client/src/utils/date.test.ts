import { describe, expect, it } from 'vitest'
import { formatRelativeTime } from '@/utils/date'

const now = new Date('2026-01-31T12:00:00Z').getTime()
const ago = (ms: number) => new Date(now - ms).toISOString()
const MINUTE = 60 * 1000
const HOUR = 60 * MINUTE
const DAY = 24 * HOUR

describe('formatRelativeTime', () => {
    it('returns just now under a minute', () => {
        expect(formatRelativeTime(ago(30 * 1000), now)).toBe('just now')
    })

    it('treats future dates as just now', () => {
        expect(formatRelativeTime(ago(-5 * MINUTE), now)).toBe('just now')
    })

    it('returns minutes', () => {
        expect(formatRelativeTime(ago(5 * MINUTE), now)).toBe('5m ago')
    })

    it('returns hours', () => {
        expect(formatRelativeTime(ago(2 * HOUR + 10 * MINUTE), now)).toBe('2h ago')
    })

    it('returns days', () => {
        expect(formatRelativeTime(ago(3 * DAY), now)).toBe('3d ago')
    })

    it('falls back to the date after 30 days', () => {
        const result = formatRelativeTime(ago(45 * DAY), now)
        expect(result).not.toContain('ago')
        expect(result).toContain('2025')
    })
})
