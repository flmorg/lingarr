import { describe, expect, it } from 'vitest'
import { IDashboardOverview, IRequestProgress, TRANSLATION_STATUS } from '@/ts'
import { applyRequestProgress } from '@/utils/dashboard'

const overview: IDashboardOverview = {
    inProgress: [{ id: 1, title: 'A', progress: 10, processedLines: 1, totalLines: 10 }],
    pendingCount: 2,
    recentFailures: [],
    services: []
}

const progress = (overrides: Partial<IRequestProgress>): IRequestProgress => ({
    id: 1,
    jobId: 'job',
    status: TRANSLATION_STATUS.INPROGRESS,
    jobType: null,
    progress: 50,
    processedLines: 5,
    totalLines: 10,
    completed: false,
    proofreadChangedLines: null,
    proofreadCheckedLines: null,
    ...overrides
})

describe('applyRequestProgress', () => {
    it('updates progress of a known in progress request without refetching', () => {
        const result = applyRequestProgress(overview, progress({}))
        expect(result.refetch).toBe(false)
        expect(result.overview.inProgress[0].progress).toBe(50)
        expect(result.overview.inProgress[0].processedLines).toBe(5)
    })

    it('refetches when an unknown request starts', () => {
        expect(applyRequestProgress(overview, progress({ id: 9 })).refetch).toBe(true)
    })

    it('refetches when a known request finishes', () => {
        const result = applyRequestProgress(
            overview,
            progress({ status: TRANSLATION_STATUS.FAILED })
        )
        expect(result.refetch).toBe(true)
    })

    it('ignores completion of an unknown request', () => {
        const result = applyRequestProgress(
            overview,
            progress({ id: 9, status: TRANSLATION_STATUS.COMPLETED })
        )
        expect(result.refetch).toBe(false)
    })
})
