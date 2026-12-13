import {
    ITranslationRequest,
    ITranslationRequestFilter,
    TRANSLATION_STATUS,
    TranslationStatus
} from '@/ts'

const MIN_ETA_FRACTION = 0.05
const MIN_ETA_LINES = 20
const DEFAULT_SORT = 'CreatedAt'
const SORT_VALUES = ['CreatedAt', 'CompletedAt', 'Title']
const STATUS_VALUES: TranslationStatus[] = Object.values(TRANSLATION_STATUS)

export const formatCompactDuration = (milliseconds: number) => {
    const totalSeconds = Math.max(0, Math.round(milliseconds / 1000))
    const hours = Math.floor(totalSeconds / 3600)
    const minutes = Math.floor((totalSeconds % 3600) / 60)
    if (hours > 0) {
        return `${hours}h ${minutes}m`
    }
    if (minutes > 0) {
        return `${minutes}m`
    }
    return `${totalSeconds}s`
}

export const getRequestTime = (item: ITranslationRequest, now: number = Date.now()) => {
    if (!item.startedAt) {
        return null
    }
    const startedAt = new Date(item.startedAt).getTime()

    if (item.status === TRANSLATION_STATUS.INPROGRESS) {
        const elapsed = Math.max(0, now - startedAt)
        const processed = item.processedLines ?? 0
        const total = item.totalLines ?? 0
        const enoughProgress =
            total > 0 && (processed >= MIN_ETA_LINES || processed / total >= MIN_ETA_FRACTION)
        if (!enoughProgress || processed <= 0) {
            return formatCompactDuration(elapsed)
        }
        const remaining = Math.max(0, total - processed)
        const eta = (elapsed / processed) * remaining
        return `${formatCompactDuration(elapsed)} · ETA ${formatCompactDuration(eta)}`
    }

    if (item.status === TRANSLATION_STATUS.COMPLETED && item.completedAt) {
        const duration = new Date(item.completedAt).getTime() - startedAt
        return duration > 0 ? `took ${formatCompactDuration(duration)}` : null
    }

    return null
}

export const getFirstLine = (text?: string | null) => {
    return text?.split(/\r?\n/).find((line) => line.trim() !== '')?.trim() ?? ''
}

export const filterToQuery = (filter: ITranslationRequestFilter) => {
    const query: Record<string, string> = {}
    if (filter.searchQuery) {
        query.q = filter.searchQuery
    }
    if (filter.sortBy !== DEFAULT_SORT) {
        query.sort = filter.sortBy
    }
    if (filter.isAscending) {
        query.asc = '1'
    }
    if (filter.pageNumber > 1) {
        query.page = String(filter.pageNumber)
    }
    if (filter.statuses.length > 0) {
        query.status = filter.statuses.join(',')
    }
    return query
}

const firstValue = (value: unknown) => {
    const single = Array.isArray(value) ? value[0] : value
    return typeof single === 'string' ? single : ''
}

export const queryToFilter = (query: Record<string, unknown>): ITranslationRequestFilter => {
    const sort = firstValue(query.sort)
    const page = parseInt(firstValue(query.page), 10)
    const statuses = firstValue(query.status)
        .split(',')
        .filter((status): status is TranslationStatus =>
            STATUS_VALUES.includes(status as TranslationStatus)
        )

    return {
        searchQuery: firstValue(query.q),
        sortBy: SORT_VALUES.includes(sort) ? sort : DEFAULT_SORT,
        isAscending: firstValue(query.asc) === '1',
        pageNumber: page > 0 ? page : 1,
        statuses
    }
}
