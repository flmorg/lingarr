import { describe, expect, it } from 'vitest'
import { applyTemplateFix, validateRequestTemplate } from '@/utils/requestTemplate'

describe('validateRequestTemplate', () => {
    it('accepts valid values and placeholders', () => {
        const template = JSON.stringify({
            model: '{model}',
            temperature: 0.1,
            top_p: '{topP}',
            max_tokens: 100,
            stream: false
        })
        expect(validateRequestTemplate(template)).toEqual([])
    })

    it('warns about numeric strings and offers a fix', () => {
        const template = JSON.stringify({ options: { temperature: '0.1' } })
        const [warning] = validateRequestTemplate(template)
        expect(warning.path).toEqual(['options', 'temperature'])
        expect(warning.fixedValue).toBe(0.1)
        expect(JSON.parse(applyTemplateFix(template, warning))).toEqual({
            options: { temperature: 0.1 }
        })
    })

    it('warns about non positive or fractional token limits', () => {
        const template = JSON.stringify({ max_tokens: 0, max_completion_tokens: 1.5 })
        const warnings = validateRequestTemplate(template)
        expect(warnings.map((warning) => warning.field)).toEqual([
            'max_tokens',
            'max_completion_tokens'
        ])
        expect(warnings.every((warning) => warning.fixedValue === undefined)).toBe(true)
    })

    it('warns about a non boolean stream and ignores invalid json', () => {
        const [warning] = validateRequestTemplate('{"stream":"true"}')
        expect(warning.fixedValue).toBe(true)
        expect(validateRequestTemplate('{')).toEqual([])
    })
})
