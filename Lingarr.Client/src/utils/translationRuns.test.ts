import { describe, expect, it } from 'vitest'
import { buildPhases, buildRuns } from '@/utils/translationRuns'
import { ITranslationRequestEvent, TRANSLATION_JOB_TYPE, TRANSLATION_STATUS } from '@/ts'

const base = Date.parse('2026-01-31T12:00:00Z')
let nextId = 1
const event = (
    status: ITranslationRequestEvent['status'],
    seconds: number,
    message: string | null = null
): ITranslationRequestEvent => ({
    id: nextId++,
    status,
    message,
    createdAt: new Date(base + seconds * 1000).toISOString()
})

describe('buildRuns', () => {
    it('measures wait from pending to in progress', () => {
        const runs = buildRuns(
            [
                event(TRANSLATION_STATUS.PENDING, 0),
                event(TRANSLATION_STATUS.INPROGRESS, 5),
                event(TRANSLATION_STATUS.COMPLETED, 15)
            ],
            base
        )
        expect(runs).toHaveLength(1)
        expect(runs[0].kind).toBe(TRANSLATION_JOB_TYPE.TRANSLATION)
        expect(runs[0].waited).toBe(5000)
        expect(runs[0].duration).toBe(10000)
        expect(runs[0].status).toBe(TRANSLATION_STATUS.COMPLETED)
    })

    it('has no wait without a pending event', () => {
        const runs = buildRuns([event(TRANSLATION_STATUS.INPROGRESS, 0)], base + 3000)
        expect(runs[0].waited).toBeNull()
        expect(runs[0].end).toBeNull()
        expect(runs[0].duration).toBe(3000)
    })

    it('detects proofread runs by message', () => {
        const runs = buildRuns(
            [
                event(TRANSLATION_STATUS.INPROGRESS, 0),
                event(TRANSLATION_STATUS.COMPLETED, 1),
                event(TRANSLATION_STATUS.PENDING, 2),
                event(TRANSLATION_STATUS.INPROGRESS, 4, 'Proofread started'),
                event(TRANSLATION_STATUS.FAILED, 6)
            ],
            base
        )
        expect(runs.map((run) => run.kind)).toEqual([
            TRANSLATION_JOB_TYPE.TRANSLATION,
            TRANSLATION_JOB_TYPE.PROOFREAD
        ])
        expect(runs[1].waited).toBe(2000)
        expect(runs[1].status).toBe(TRANSLATION_STATUS.FAILED)
    })

    it.each([
        TRANSLATION_STATUS.CANCELLED,
        TRANSLATION_STATUS.INTERRUPTED,
        TRANSLATION_STATUS.FAILED
    ])('closes a run on %s', (status) => {
        const runs = buildRuns([event(TRANSLATION_STATUS.INPROGRESS, 0), event(status, 2)], base)
        expect(runs[0].end).not.toBeNull()
        expect(runs[0].status).toBe(status)
    })

    it('sorts events before building', () => {
        const runs = buildRuns(
            [event(TRANSLATION_STATUS.COMPLETED, 2), event(TRANSLATION_STATUS.INPROGRESS, 0)],
            base
        )
        expect(runs[0].duration).toBe(2000)
    })
})

describe('buildPhases', () => {
    it('sums durations per kind and uses the first wait', () => {
        const runs = buildRuns(
            [
                event(TRANSLATION_STATUS.PENDING, 0),
                event(TRANSLATION_STATUS.INPROGRESS, 1),
                event(TRANSLATION_STATUS.FAILED, 3),
                event(TRANSLATION_STATUS.PENDING, 10),
                event(TRANSLATION_STATUS.INPROGRESS, 20),
                event(TRANSLATION_STATUS.COMPLETED, 25)
            ],
            base
        )
        const phases = buildPhases(runs)
        expect(phases).toHaveLength(1)
        expect(phases[0]).toMatchObject({ kind: 'Translation', count: 2, took: 7000, waited: 1000 })
    })
})
