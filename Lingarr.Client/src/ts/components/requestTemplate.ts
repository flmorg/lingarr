export const TEMPLATE_FIELD_TYPE = {
    NUMBER: 'number',
    POSITIVE_INTEGER: 'positiveInteger',
    BOOLEAN: 'boolean'
} as const

export type TemplateFieldType = (typeof TEMPLATE_FIELD_TYPE)[keyof typeof TEMPLATE_FIELD_TYPE]

export const TEMPLATE_FIELD_TYPES: Record<string, TemplateFieldType> = {
    temperature: TEMPLATE_FIELD_TYPE.NUMBER,
    top_p: TEMPLATE_FIELD_TYPE.NUMBER,
    frequency_penalty: TEMPLATE_FIELD_TYPE.NUMBER,
    presence_penalty: TEMPLATE_FIELD_TYPE.NUMBER,
    max_tokens: TEMPLATE_FIELD_TYPE.POSITIVE_INTEGER,
    max_completion_tokens: TEMPLATE_FIELD_TYPE.POSITIVE_INTEGER,
    stream: TEMPLATE_FIELD_TYPE.BOOLEAN
}

export interface ITemplateWarning {
    path: string[]
    field: string
    message: string
    fixLabel?: string
    fixedValue?: number | boolean
}
