import { acceptHMRUpdate, defineStore } from 'pinia'
import {
    IActiveTranslation,
    IPagedResult,
    IProofreadLineApplyRequest,
    IProofreadStatus,
    IRequestProgress,
    ITranslationQueueStatus,
    ITranslationRequest,
    ITranslationRequestFilter,
    IUseTranslationRequestStore,
    TRANSLATION_STATUS,
    TranslationStatus
} from '@/ts'
import services from '@/services'

export const useTranslationRequestStore = defineStore('translateRequest', {
    state: (): IUseTranslationRequestStore => ({
        activeTranslations: [],
        translationRequests: {
            totalCount: 0,
            pageSize: 0,
            pageNumber: 0,
            items: []
        },
        filter: {
            searchQuery: '',
            sortBy: 'CreatedAt',
            isAscending: false,
            pageNumber: 1,
            statuses: []
        },
        queue: null,
        selectedRequests: [] as ITranslationRequest[],
        selectAll: false,
        proofreadSupported: false
    }),
    getters: {
        getActiveTranslationCount: (state: IUseTranslationRequestStore): number =>
            state.activeTranslations.length,
        getTranslationRequests(): IPagedResult<ITranslationRequest> {
            return this.translationRequests
        },
        getFilter: (state: IUseTranslationRequestStore): ITranslationRequestFilter =>
            state.filter,
        getSelectedRequests: (state: IUseTranslationRequestStore): ITranslationRequest[] =>
            state.selectedRequests
    },
    actions: {
        async setFilter(filterVal: ITranslationRequestFilter) {
            const filterChanged =
                filterVal.searchQuery !== this.filter.searchQuery ||
                filterVal.statuses.join() !== this.filter.statuses.join()
            this.filter = filterChanged ? { ...filterVal, pageNumber: 1 } : filterVal
            await this.fetch()
        },
        async applyFilter(filterVal: ITranslationRequestFilter) {
            this.filter = filterVal
            await this.fetch()
        },
        async fetch() {
            this.translationRequests = await services.translationRequest.requests<
                IPagedResult<ITranslationRequest>
            >(
                this.filter.pageNumber,
                this.filter.searchQuery,
                this.filter.sortBy,
                this.filter.isAscending,
                this.filter.statuses
            )
        },
        async fetchQueue() {
            this.queue = await services.translationRequest.getQueue<ITranslationQueueStatus>()
        },
        setQueuePaused(paused: boolean) {
            if (this.queue) {
                this.queue = { ...this.queue, paused }
            }
        },
        async toggleQueuePaused() {
            if (this.queue?.paused) {
                await services.translationRequest.resumeQueue()
            } else {
                await services.translationRequest.pauseQueue()
            }
            await this.fetchQueue()
        },
        setActiveTranslations(activeTranslations: IActiveTranslation[]) {
            this.activeTranslations = activeTranslations
        },
        async fetchActiveTranslations() {
            this.activeTranslations =
                await services.translationRequest.getActiveTranslations<IActiveTranslation[]>()
        },
        async cancel(translationRequest: ITranslationRequest) {
            await services.translationRequest.cancel<string>(translationRequest)
        },
        async remove(translationRequest: ITranslationRequest) {
            await services.translationRequest.remove<string>(translationRequest).finally(() => {
                this.translationRequests.items = this.translationRequests.items.filter(
                    (request) => request.id !== translationRequest.id
                )
            })
        },
        async retry(translationRequest: ITranslationRequest) {
            await services.translationRequest.retry<string>(translationRequest)
            await this.fetch()
        },
        async runNext(translationRequest: ITranslationRequest) {
            await services.translationRequest.runNext<string>(translationRequest)
            await this.fetch()
        },
        async resume(translationRequest: ITranslationRequest) {
            await services.translationRequest.resume<string>(translationRequest)
            await this.fetch()
        },
        async proofread(translationRequest: ITranslationRequest) {
            await services.translationRequest.proofread<string>(translationRequest)
            await this.fetch()
        },
        async applyProofreadLine(request: IProofreadLineApplyRequest) {
            return await services.translationRequest.applyProofreadLine<string>(request)
        },
        async fetchProofreadStatus() {
            const status = await services.translate.proofreadStatus<IProofreadStatus>()
            this.proofreadSupported = status.supported
        },
        async updateProgress(requestProgress: IRequestProgress) {
            const completionStatuses: TranslationStatus[] = [
                TRANSLATION_STATUS.CANCELLED,
                TRANSLATION_STATUS.FAILED,
                TRANSLATION_STATUS.COMPLETED,
                TRANSLATION_STATUS.INTERRUPTED
            ]

            this.translationRequests.items = this.translationRequests.items.map(
                (request: ITranslationRequest) => {
                    if (request.id === requestProgress.id) {
                        if (
                            completionStatuses.includes(request.status) &&
                            !completionStatuses.includes(requestProgress.status)
                        ) {
                            return request
                        }
                        return {
                            ...request,
                            status: requestProgress.status,
                            jobType: requestProgress.jobType,
                            progress: requestProgress.progress,
                            processedLines: requestProgress.processedLines,
                            totalLines: requestProgress.totalLines,
                            completedAt: requestProgress.completedAt,
                            errorMessage: requestProgress.errorMessage ?? request.errorMessage,
                            stackTrace: requestProgress.stackTrace ?? request.stackTrace,
                            proofreadChangedLines:
                                requestProgress.proofreadChangedLines ?? undefined,
                            proofreadCheckedLines:
                                requestProgress.proofreadCheckedLines ?? undefined
                        }
                    }
                    return request
                }
            )
        },
        clearSelection() {
            this.selectedRequests = []
            this.selectAll = false
        },
        toggleSelectAll() {
            this.selectAll = !this.selectAll
            if (this.selectAll) {
                this.selectedRequests = [...this.translationRequests.items]
            } else {
                this.selectedRequests = []
            }
        },

        toggleSelect(request: ITranslationRequest) {
            const index = this.selectedRequests.findIndex((r) => r.id === request.id)
            if (index === -1) {
                this.selectedRequests.push(request)
            } else {
                this.selectedRequests.splice(index, 1)
            }
            this.selectAll = this.selectedRequests.length === this.translationRequests.items.length
        }
    }
})
export default useTranslationRequestStore

if (import.meta.hot) {
    import.meta.hot.accept(acceptHMRUpdate(useTranslationRequestStore, import.meta.hot))
}
