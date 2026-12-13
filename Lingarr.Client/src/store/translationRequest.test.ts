import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { IRequestProgress, ITranslationRequest, TRANSLATION_STATUS, TranslationStatus } from '@/ts'
import useTranslationRequestStore from '@/store/translationRequest'

const request = (id: number, status: TranslationStatus, extra = {}) =>
    ({ id, status, progress: 0, errorMessage: null, stackTrace: null, ...extra }) as ITranslationRequest

const progress = (id: number, status: TranslationStatus, extra = {}) =>
    ({
        id,
        status,
        jobType: null,
        progress: 50,
        processedLines: 5,
        totalLines: 10,
        completed: false,
        proofreadChangedLines: null,
        proofreadCheckedLines: null,
        ...extra
    }) as IRequestProgress

describe('translationRequest store updateProgress', () => {
    beforeEach(() => {
        setActivePinia(createPinia())
    })

    it('merges progress into the matching request only', async () => {
        const store = useTranslationRequestStore()
        store.translationRequests.items = [
            request(1, TRANSLATION_STATUS.PENDING),
            request(2, TRANSLATION_STATUS.PENDING)
        ]

        await store.updateProgress(progress(1, TRANSLATION_STATUS.INPROGRESS))

        expect(store.translationRequests.items[0]).toMatchObject({
            status: TRANSLATION_STATUS.INPROGRESS,
            progress: 50,
            processedLines: 5,
            totalLines: 10
        })
        expect(store.translationRequests.items[1].status).toBe(TRANSLATION_STATUS.PENDING)
    })

    it('ignores a non terminal update for a finished request', async () => {
        const store = useTranslationRequestStore()
        store.translationRequests.items = [request(1, TRANSLATION_STATUS.COMPLETED)]

        await store.updateProgress(progress(1, TRANSLATION_STATUS.INPROGRESS))

        expect(store.translationRequests.items[0].status).toBe(TRANSLATION_STATUS.COMPLETED)
        expect(store.translationRequests.items[0].progress).toBe(0)
    })

    it('applies a terminal update to a finished request', async () => {
        const store = useTranslationRequestStore()
        store.translationRequests.items = [request(1, TRANSLATION_STATUS.FAILED)]

        await store.updateProgress(progress(1, TRANSLATION_STATUS.COMPLETED))

        expect(store.translationRequests.items[0].status).toBe(TRANSLATION_STATUS.COMPLETED)
    })

    it('keeps the previous error when the update has none', async () => {
        const store = useTranslationRequestStore()
        store.translationRequests.items = [
            request(1, TRANSLATION_STATUS.INPROGRESS, { errorMessage: 'boom', stackTrace: 'trace' })
        ]

        await store.updateProgress(progress(1, TRANSLATION_STATUS.INPROGRESS))
        expect(store.translationRequests.items[0]).toMatchObject({
            errorMessage: 'boom',
            stackTrace: 'trace'
        })

        await store.updateProgress(
            progress(1, TRANSLATION_STATUS.FAILED, { errorMessage: 'new', stackTrace: 'new trace' })
        )
        expect(store.translationRequests.items[0]).toMatchObject({
            errorMessage: 'new',
            stackTrace: 'new trace'
        })
    })
})
