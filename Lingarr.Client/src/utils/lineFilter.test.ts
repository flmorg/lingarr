import { describe, expect, it } from 'vitest'
import { LINE_FILTER, filterLines } from '@/utils/lineFilter'
import { ISubtitleLineComparison } from '@/ts'

const lines: ISubtitleLineComparison[] = [
    { position: 1, source: 'Hello there', target: 'Hallo daar' },
    { position: 2, source: 'Go now', target: 'go  now' },
    { position: 3, source: 'Thanks', target: 'Bedankt', proofreadChanged: true }
]

const positions = (result: ISubtitleLineComparison[]) => result.map((line) => line.position)

describe('filterLines', () => {
    it('returns everything for All with no query', () => {
        expect(positions(filterLines(lines, LINE_FILTER.ALL, '', new Set()))).toEqual([1, 2, 3])
    })

    it('keeps lines changed by proofread', () => {
        expect(positions(filterLines(lines, LINE_FILTER.CHANGED, '', new Set()))).toEqual([3])
    })

    it('keeps lines identical to source ignoring case and whitespace', () => {
        expect(positions(filterLines(lines, LINE_FILTER.IDENTICAL, '', new Set()))).toEqual([2])
    })

    it('keeps selected lines', () => {
        expect(positions(filterLines(lines, LINE_FILTER.SELECTED, '', new Set([1, 3])))).toEqual([
            1, 3
        ])
    })

    it('searches source and target case-insensitively', () => {
        expect(positions(filterLines(lines, LINE_FILTER.ALL, 'HALLO', new Set()))).toEqual([1])
        expect(positions(filterLines(lines, LINE_FILTER.ALL, 'thanks', new Set()))).toEqual([3])
    })

    it('combines the filter with the search', () => {
        expect(positions(filterLines(lines, LINE_FILTER.CHANGED, 'hello', new Set()))).toEqual([])
    })
})
