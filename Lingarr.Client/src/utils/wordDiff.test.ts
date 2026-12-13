import { describe, expect, it } from 'vitest'
import { diffWords } from '@/utils/wordDiff'

describe('diffWords', () => {
    it('returns one same part for identical text', () => {
        expect(diffWords('hello world', 'hello world')).toEqual([
            { type: 'same', text: 'hello world' }
        ])
    })

    it('marks a replaced word as removed and added', () => {
        expect(diffWords('the cat sat', 'the dog sat')).toEqual([
            { type: 'same', text: 'the ' },
            { type: 'removed', text: 'cat' },
            { type: 'added', text: 'dog' },
            { type: 'same', text: ' sat' }
        ])
    })

    it('marks inserted words as added', () => {
        const parts = diffWords('a c', 'a b c')
        expect(parts.filter((part) => part.type === 'added').map((part) => part.text.trim())).toEqual([
            'b'
        ])
        expect(parts.some((part) => part.type === 'removed')).toBe(false)
    })

    it('handles empty input', () => {
        expect(diffWords('', 'new')).toEqual([{ type: 'added', text: 'new' }])
        expect(diffWords('old', '')).toEqual([{ type: 'removed', text: 'old' }])
        expect(diffWords('', '')).toEqual([])
    })

    it('rebuilds both sides from the parts', () => {
        const previous = 'Ich habe es gesehen, wirklich.'
        const next = 'Ich hab es gesehen, wirklich!'
        const parts = diffWords(previous, next)
        const rebuiltPrevious = parts
            .filter((part) => part.type !== 'added')
            .map((part) => part.text)
            .join('')
        const rebuiltNext = parts
            .filter((part) => part.type !== 'removed')
            .map((part) => part.text)
            .join('')
        expect(rebuiltPrevious).toBe(previous)
        expect(rebuiltNext).toBe(next)
    })
})
