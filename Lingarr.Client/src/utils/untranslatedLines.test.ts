import { describe, expect, it } from 'vitest'
import { isUntranslated } from '@/utils/untranslatedLines'

describe('isUntranslated', () => {
    it.each([
        ['I will be right back.', 'I will be right back.'],
        ['I will be right back.', '  i will be   RIGHT back. '],
        ['<i>Where are you going?</i>', 'Where are you going?'],
        ['GET OUT OF MY HOUSE NOW', 'GET OUT OF MY HOUSE NOW']
    ])('flags %s', (source, target) => {
        expect(isUntranslated(source, target)).toBe(true)
    })

    it.each([
        ['I will be right back.', 'Ik ben zo terug.'],
        ['12', '12'],
        ['...', '...'],
        ['♪ ♪', '♪ ♪'],
        ['JOHN', 'JOHN'],
        ['MARY JANE', 'MARY JANE']
    ])('ignores %s', (source, target) => {
        expect(isUntranslated(source, target)).toBe(false)
    })
})
