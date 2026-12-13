import { ISubtitleLineComparison } from '@/ts'

export const LINE_FILTER = {
    ALL: 'All',
    CHANGED: 'Changed by proofread',
    IDENTICAL: 'Identical to source',
    SELECTED: 'Selected'
} as const

export type LineFilter = (typeof LINE_FILTER)[keyof typeof LINE_FILTER]

function normalize(text: string): string {
    return text.replace(/\s+/g, ' ').trim().toLowerCase()
}

export function filterLines(
    lines: ISubtitleLineComparison[],
    filter: LineFilter,
    query: string,
    selected: ReadonlySet<number>
): ISubtitleLineComparison[] {
    const needle = normalize(query)
    return lines.filter((line) => {
        if (filter === LINE_FILTER.CHANGED && !line.proofreadChanged) {
            return false
        }
        if (filter === LINE_FILTER.IDENTICAL && normalize(line.source) !== normalize(line.target)) {
            return false
        }
        if (filter === LINE_FILTER.SELECTED && !selected.has(line.position)) {
            return false
        }
        return (
            needle === '' ||
            normalize(line.source).includes(needle) ||
            normalize(line.target).includes(needle)
        )
    })
}
