export const DIFF_PART = {
    SAME: 'same',
    ADDED: 'added',
    REMOVED: 'removed'
} as const

export type DiffPartType = (typeof DIFF_PART)[keyof typeof DIFF_PART]

export interface IDiffPart {
    type: DiffPartType
    text: string
}

function tokenize(text: string): string[] {
    return text.split(/(\s+)/).filter((token) => token.length > 0)
}

function push(parts: IDiffPart[], type: DiffPartType, text: string) {
    const last = parts[parts.length - 1]
    if (last && last.type === type) {
        last.text += text
    } else {
        parts.push({ type, text })
    }
}

export function diffWords(previous: string, next: string): IDiffPart[] {
    const before = tokenize(previous)
    const after = tokenize(next)
    const table: number[][] = Array.from({ length: before.length + 1 }, () =>
        Array.from({ length: after.length + 1 }, () => 0)
    )
    for (let i = before.length - 1; i >= 0; i--) {
        for (let j = after.length - 1; j >= 0; j--) {
            table[i][j] =
                before[i] === after[j]
                    ? table[i + 1][j + 1] + 1
                    : Math.max(table[i + 1][j], table[i][j + 1])
        }
    }

    const parts: IDiffPart[] = []
    let i = 0
    let j = 0
    while (i < before.length && j < after.length) {
        if (before[i] === after[j]) {
            push(parts, DIFF_PART.SAME, before[i])
            i++
            j++
        } else if (table[i + 1][j] >= table[i][j + 1]) {
            push(parts, DIFF_PART.REMOVED, before[i])
            i++
        } else {
            push(parts, DIFF_PART.ADDED, after[j])
            j++
        }
    }
    while (i < before.length) {
        push(parts, DIFF_PART.REMOVED, before[i++])
    }
    while (j < after.length) {
        push(parts, DIFF_PART.ADDED, after[j++])
    }
    return parts
}
