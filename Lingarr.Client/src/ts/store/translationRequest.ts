import {
    IActiveTranslation,
    IFilter,
    IPagedResult,
    ITranslationQueueStatus,
    ITranslationRequest,
    TranslationStatus
} from '@/ts'

export type ITranslationRequestFilter = IFilter & {
    statuses: TranslationStatus[]
}

export interface IUseTranslationRequestStore {
    activeTranslations: IActiveTranslation[]
    translationRequests: IPagedResult<ITranslationRequest>
    filter: ITranslationRequestFilter
    queue: ITranslationQueueStatus | null
    selectedRequests: ITranslationRequest[]
    selectAll: boolean
    proofreadSupported: boolean
}
