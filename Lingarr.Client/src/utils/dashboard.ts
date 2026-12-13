import { IDashboardOverview, IRequestProgress, TRANSLATION_STATUS } from '@/ts'

export interface IProgressApplyResult {
    overview: IDashboardOverview
    refetch: boolean
}

export const applyRequestProgress = (
    overview: IDashboardOverview,
    progress: IRequestProgress
): IProgressApplyResult => {
    const known = overview.inProgress.some((request) => request.id === progress.id)
    if (progress.status !== TRANSLATION_STATUS.INPROGRESS) {
        return { overview, refetch: known || progress.status === TRANSLATION_STATUS.PENDING }
    }
    if (!known) {
        return { overview, refetch: true }
    }
    return {
        overview: {
            ...overview,
            inProgress: overview.inProgress.map((request) =>
                request.id === progress.id
                    ? {
                          ...request,
                          progress: progress.progress,
                          processedLines: progress.processedLines,
                          totalLines: progress.totalLines
                      }
                    : request
            )
        },
        refetch: false
    }
}
