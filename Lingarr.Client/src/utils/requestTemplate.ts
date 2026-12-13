import {
    ITemplateWarning,
    TEMPLATE_FIELD_TYPE,
    TEMPLATE_FIELD_TYPES,
    TemplateFieldType
} from '@/ts'

const PLACEHOLDER_PATTERN = /\{\w+\}/

const checkValue = (
    type: TemplateFieldType,
    value: unknown
): Pick<ITemplateWarning, 'message' | 'fixLabel' | 'fixedValue'> | null => {
    if (typeof value === 'string' && PLACEHOLDER_PATTERN.test(value)) {
        return null
    }

    switch (type) {
        case TEMPLATE_FIELD_TYPE.NUMBER: {
            if (typeof value === 'number') {
                return null
            }
            const parsed = Number(value)
            if (typeof value === 'string' && value.trim() !== '' && Number.isFinite(parsed)) {
                return {
                    message: 'must be a number, not a string',
                    fixLabel: 'Convert to number',
                    fixedValue: parsed
                }
            }
            return { message: 'must be a number' }
        }
        case TEMPLATE_FIELD_TYPE.POSITIVE_INTEGER: {
            if (typeof value === 'number') {
                return Number.isInteger(value) && value > 0
                    ? null
                    : { message: 'must be a positive integer' }
            }
            const parsed = Number(value)
            if (typeof value === 'string' && Number.isInteger(parsed) && parsed > 0) {
                return {
                    message: 'must be a positive integer, not a string',
                    fixLabel: 'Convert to number',
                    fixedValue: parsed
                }
            }
            return { message: 'must be a positive integer' }
        }
        case TEMPLATE_FIELD_TYPE.BOOLEAN: {
            if (typeof value === 'boolean') {
                return null
            }
            if (value === 'true' || value === 'false') {
                return {
                    message: 'must be a boolean, not a string',
                    fixLabel: 'Convert to boolean',
                    fixedValue: value === 'true'
                }
            }
            return { message: 'must be a boolean' }
        }
    }
}

const collect = (node: unknown, path: string[], warnings: ITemplateWarning[]): void => {
    if (Array.isArray(node)) {
        node.forEach((item, index) => collect(item, [...path, String(index)], warnings))
        return
    }
    if (node === null || typeof node !== 'object') {
        return
    }

    for (const [key, value] of Object.entries(node)) {
        const type = TEMPLATE_FIELD_TYPES[key]
        const result = type ? checkValue(type, value) : null
        if (result) {
            warnings.push({ path: [...path, key], field: key, ...result })
        }
        collect(value, [...path, key], warnings)
    }
}

export const validateRequestTemplate = (template: string): ITemplateWarning[] => {
    let parsed: unknown
    try {
        parsed = JSON.parse(template)
    } catch {
        return []
    }

    const warnings: ITemplateWarning[] = []
    collect(parsed, [], warnings)
    return warnings
}

export const applyTemplateFix = (template: string, warning: ITemplateWarning): string => {
    const parsed = JSON.parse(template)
    let target = parsed
    for (const segment of warning.path.slice(0, -1)) {
        target = target[segment]
    }
    target[warning.path[warning.path.length - 1]] = warning.fixedValue
    return JSON.stringify(parsed)
}
