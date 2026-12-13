import { describe, expect, it } from 'vitest'
import {
    filterToQuery,
    formatCompactDuration,
    getFirstLine,
    getRequestTime,
    queryToFilter
} from '@/utils/translationRequest'
import { ITranslationRequest, MEDIA_TYPE, TRANSLATION_STATUS } from '@/ts'

const MINUTE = 60 * 1000
const now = new Date('2026-01-31T12:00:00Z').getTime()

const request = (overrides: Partial<ITranslationRequest>): ITranslationRequest => ({
    id: 1,
    jobId: 'job',
    title: 'Title',
    sourceLanguage: 'en',
    targetLanguage: 'nl',
    mediaType: MEDIA_TYPE.MOVIE,
    status: TRANSLATION_STATUS.INPROGRESS,
    progress: 0,
    ...overrides
})

describe('formatCompactDuration', () => {
    it('formats seconds, minutes and hours', () => {
        expect(formatCompactDuration(45 * 1000)).toBe('45s')
        expect(formatCompactDuration(12 * MINUTE)).toBe('12m')
        expect(formatCompactDuration(65 * MINUTE)).toBe('1h 5m')
    })
})

describe('getRequestTime', () => {
    const startedAt = new Date(now - 10 * MINUTE).toISOString()

    it('returns nothing without a start time', () => {
        expect(getRequestTime(request({}), now)).toBeNull()
    })

    it('shows only elapsed time before enough progress', () => {
        const item = request({ startedAt, processedLines: 5, totalLines: 1000 })
        expect(getRequestTime(item, now)).toBe('10m')
    })

    it('adds an ETA from the progress rate', () => {
        const item = request({ startedAt, processedLines: 250, totalLines: 1000 })
        expect(getRequestTime(item, now)).toBe('10m · ETA 30m')
    })

    it('shows the run duration for completed requests', () => {
        const item = request({
            status: TRANSLATION_STATUS.COMPLETED,
            startedAt,
            completedAt: new Date(now).toISOString()
        })
        expect(getRequestTime(item, now)).toBe('took 10m')
    })

    it('shows nothing for other statuses', () => {
        expect(getRequestTime(request({ status: TRANSLATION_STATUS.FAILED, startedAt }), now))
            .toBeNull()
    })
})

describe('getFirstLine', () => {
    it('returns the first non-empty line', () => {
        expect(getFirstLine('\nfirst\nsecond')).toBe('first')
        expect(getFirstLine(null)).toBe('')
    })
})

describe('translation filter query', () => {
    it('omits defaults', () => {
        const filter = queryToFilter({})
        expect(filterToQuery(filter)).toEqual({})
    })

    it('round trips every field', () => {
        const query = { q: 'show', sort: 'Title', asc: '1', page: '3', status: 'Pending,Failed' }
        const filter = queryToFilter(query)
        expect(filter).toEqual({
            searchQuery: 'show',
            sortBy: 'Title',
            isAscending: true,
            pageNumber: 3,
            statuses: ['Pending', 'Failed']
        })
        expect(filterToQuery(filter)).toEqual(query)
    })

    it('ignores invalid values', () => {
        const filter = queryToFilter({ sort: 'Nope', page: '-2', status: 'Bogus,Failed' })
        expect(filter.sortBy).toBe('CreatedAt')
        expect(filter.pageNumber).toBe(1)
        expect(filter.statuses).toEqual(['Failed'])
    })
})
