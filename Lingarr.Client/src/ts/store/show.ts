import { IFilter, IIncludeSummary, IPagedResult, IShow, IShowCoverage } from '@/ts'

export interface IUseShowStore {
    shows: IPagedResult<IShow>
    filter: IFilter
    selectedShows: IShow[]
    selectAll: boolean
    includeSummary: IIncludeSummary
    coverage: Record<number, IShowCoverage>
}
