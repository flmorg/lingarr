export interface IDashboardActiveRequest {
    id: number
    title: string
    progress: number
    processedLines: number | null
    totalLines: number | null
}

export interface IDashboardFailure {
    id: number
    title: string
    failedAt: string
    error: string | null
}

export interface IDashboardServiceState {
    id: number
    name: string
    provider: string
    reachable: boolean | null
    model: string | null
    modelListed: boolean | null
    modelLoaded: boolean | null
    error: string | null
}

export interface IDashboardOverview {
    inProgress: IDashboardActiveRequest[]
    pendingCount: number
    recentFailures: IDashboardFailure[]
    services: IDashboardServiceState[]
}
