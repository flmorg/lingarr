import {
    ITranslationRequestEvent,
    TRANSLATION_JOB_TYPE,
    TRANSLATION_STATUS,
    TranslationJobType,
    TranslationStatus
} from '@/ts'

export const PROOFREAD_STARTED_MESSAGE = 'Proofread started'

export interface ITranslationRun {
    kind: TranslationJobType
    start: string
    end: string | null
    status: TranslationStatus
    duration: number
    waited: number | null
    events: ITranslationRequestEvent[]
}

export interface ITranslationPhase {
    kind: TranslationJobType
    count: number
    took: number
    waited: number | null
}

const endStatuses: TranslationStatus[] = [
    TRANSLATION_STATUS.COMPLETED,
    TRANSLATION_STATUS.FAILED,
    TRANSLATION_STATUS.CANCELLED,
    TRANSLATION_STATUS.INTERRUPTED
]

export function buildRuns(events: ITranslationRequestEvent[], now: number): ITranslationRun[] {
    const sorted = [...events].sort(
        (first, second) => Date.parse(first.createdAt) - Date.parse(second.createdAt)
    )
    const result: ITranslationRun[] = []
    let current: ITranslationRun | null = null
    let queuedAt: string | null = null
    for (const event of sorted) {
        if (event.status === TRANSLATION_STATUS.PENDING && !current) {
            queuedAt = event.createdAt
        } else if (event.status === TRANSLATION_STATUS.INPROGRESS && !current) {
            current = {
                kind:
                    event.message === PROOFREAD_STARTED_MESSAGE
                        ? TRANSLATION_JOB_TYPE.PROOFREAD
                        : TRANSLATION_JOB_TYPE.TRANSLATION,
                start: event.createdAt,
                end: null,
                status: event.status,
                duration: 0,
                waited: queuedAt ? Date.parse(event.createdAt) - Date.parse(queuedAt) : null,
                events: [event]
            }
            result.push(current)
            queuedAt = null
        } else if (endStatuses.includes(event.status) && current) {
            current.end = event.createdAt
            current.status = event.status
            current.events.push(event)
            current = null
        } else if (current) {
            current.events.push(event)
        }
    }
    for (const run of result) {
        run.duration = (run.end ? Date.parse(run.end) : now) - Date.parse(run.start)
    }
    return result
}

export function buildPhases(runs: ITranslationRun[]): ITranslationPhase[] {
    return [TRANSLATION_JOB_TYPE.TRANSLATION, TRANSLATION_JOB_TYPE.PROOFREAD]
        .map((kind) => {
            const kindRuns = runs.filter((run) => run.kind === kind)
            return {
                kind,
                count: kindRuns.length,
                took: kindRuns.reduce((total, run) => total + run.duration, 0),
                waited: kindRuns[0]?.waited ?? null
            }
        })
        .filter((phase) => phase.count > 0)
}
