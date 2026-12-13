<template>
    <div class="w-full">
        <div class="bg-tertiary flex items-center p-4">
            <ButtonComponent
                variant="ghost"
                size="xs"
                @click="router.push({ name: 'translations' })">
                <ArrowLeft class="ml-1 h-3.5 w-3.5" />
            </ButtonComponent>
        </div>

        <div v-if="loading" class="flex justify-center py-12">
            <LoaderCircleIcon class="text-primary-content/50 h-8 w-8 animate-spin" />
        </div>

        <div v-else-if="detail" class="grid grid-flow-row auto-rows-max grid-cols-1 gap-4 p-4">
            <CardComponent :title="detail.title">
                <template #content>
                    <div class="grid grid-cols-2 gap-x-6 gap-y-3 md:grid-cols-4">
                        <div>
                            <span class="font-semibold">Status</span>
                            <div class="mt-1">
                                <TranslationStatus
                                    :translation-status="detail.status"
                                    :job-type="detail.jobType" />
                            </div>
                        </div>
                        <div>
                            <span class="font-semibold">Source</span>
                            <div class="mt-1">
                                <BadgeComponent
                                    classes="text-primary-content border-accent bg-secondary">
                                    {{ detail.sourceLanguage.toUpperCase() }}
                                </BadgeComponent>
                            </div>
                        </div>
                        <div>
                            <span class="font-semibold">Target</span>
                            <div class="mt-1">
                                <BadgeComponent
                                    classes="text-primary-content border-accent bg-secondary">
                                    {{ detail.targetLanguage.toUpperCase() }}
                                </BadgeComponent>
                            </div>
                        </div>
                        <div>
                            <span class="font-semibold">Media Type</span>
                            <div class="mt-1 text-sm">{{ detail.mediaType }}</div>
                        </div>
                        <div v-if="detail.createdAt">
                            <span class="font-semibold">Created At</span>
                            <div class="mt-1 text-sm">
                                {{ formatDateTime(detail.createdAt) }}
                            </div>
                        </div>
                        <div v-if="detail.completedAt">
                            <span class="font-semibold">Completed</span>
                            <div class="mt-1 text-sm">
                                {{ formatDateTime(detail.completedAt) }}
                            </div>
                        </div>
                        <template v-for="phase in phases" :key="phase.kind">
                            <div>
                                <span class="font-semibold">{{ phase.kind }} took</span>
                                <div class="mt-1 text-sm">{{ formatDuration(phase.took) }}</div>
                            </div>
                            <div v-if="phase.waited !== null">
                                <span class="font-semibold">{{ phase.kind }} waited</span>
                                <div class="mt-1 text-sm">{{ formatDuration(phase.waited) }}</div>
                            </div>
                        </template>
                        <div v-if="detail.subtitleToTranslate" class="col-span-2">
                            <span class="font-semibold">Subtitle Path</span>
                            <div class="mt-1 text-sm break-all">
                                {{ detail.subtitleToTranslate }}
                            </div>
                        </div>
                    </div>
                    <div v-if="runs.length > 0" class="flex flex-col gap-2 text-sm">
                        <span class="font-semibold">Timeline</span>
                        <ol class="border-accent/50 ml-1 border-l">
                            <li
                                v-for="(run, index) in runs"
                                :key="index"
                                class="relative pb-3 pl-4 last:pb-0">
                                <span
                                    class="bg-accent absolute top-1.5 -left-1 h-2 w-2 rounded-full"></span>
                                <div class="flex flex-wrap items-center gap-x-2 gap-y-1">
                                    <span class="font-semibold">{{ run.kind }}</span>
                                    <BadgeComponent
                                        classes="text-primary-content border-accent bg-secondary">
                                        {{ run.end ? run.status : 'Running' }}
                                    </BadgeComponent>
                                    <span class="text-primary-content/80">
                                        {{ formatDuration(run.duration) }}
                                    </span>
                                    <span
                                        v-if="run.waited !== null"
                                        class="text-primary-content/50">
                                        waited {{ formatDuration(run.waited) }}
                                    </span>
                                    <span class="text-primary-content/50">
                                        started {{ formatDateTime(run.start) }}
                                    </span>
                                </div>
                                <ul class="mt-1 flex flex-col gap-0.5 text-xs">
                                    <li
                                        v-for="event in run.events"
                                        :key="event.id"
                                        class="text-primary-content/70 flex gap-2">
                                        <span class="text-primary-content/50 w-16 shrink-0">
                                            +{{ formatDuration(eventOffset(run, event)) }}
                                        </span>
                                        <span>
                                            {{ event.status }}
                                            <template v-if="event.message">
                                                : {{ event.message }}
                                            </template>
                                        </span>
                                    </li>
                                </ul>
                            </li>
                        </ol>
                    </div>
                    <div
                        v-if="detail.errorMessage"
                        class="rounded-md border border-danger/50 bg-danger/20 p-4">
                        <div class="text-sm text-danger">{{ detail.errorMessage }}</div>
                        <details v-if="detail.stackTrace" class="mt-3">
                            <summary
                                class="cursor-pointer text-sm text-danger/70 hover:text-danger">
                                StackTrace
                            </summary>
                            <pre
                                class="mt-2 rounded bg-black/30 p-3 text-xs break-all whitespace-pre-wrap text-danger/80"
                                >{{ detail.stackTrace }}</pre>
                        </details>
                    </div>
                    <div v-if="showProgress" class="flex items-center gap-3">
                        <TranslationProgress :progress="displayProgress" />
                        <span class="text-primary-content shrink-0 text-sm font-medium">
                            {{ displayProgress }}%
                            <template v-if="lineCount">· {{ lineCount }}</template>
                        </span>
                    </div>
                </template>
            </CardComponent>

            <CardComponent v-if="reversedLines.length > 0" :title="linesTitle">
                <template #content>
                    <div class="mb-2 flex flex-wrap items-center justify-between gap-2">
                        <div v-if="retranslatable" class="flex items-center gap-2">
                            <ButtonComponent
                                variant="secondary"
                                size="xs"
                                :disabled="selectedPositions.size === 0"
                                :loading="retranslating"
                                @click="retranslateSelected">
                                Re-translate selected ({{ selectedPositions.size }})
                            </ButtonComponent>
                            <ButtonComponent
                                variant="secondary"
                                size="xs"
                                :disabled="untranslatedPositions.length === 0"
                                :loading="retranslating"
                                @click="retranslatePositions(untranslatedPositions)">
                                Fix untranslated lines ({{ untranslatedPositions.length }})
                            </ButtonComponent>
                            <ButtonComponent
                                v-if="selectedPositions.size > 0"
                                variant="ghost"
                                size="xs"
                                @click="selectedPositions.clear()">
                                Clear selection
                            </ButtonComponent>
                        </div>
                        <div class="flex flex-wrap items-center gap-2">
                            <ButtonComponent
                                v-for="option in lineFilterOptions"
                                :key="option"
                                :variant="lineFilter === option ? 'primary' : 'ghost'"
                                size="xs"
                                @click="lineFilter = option">
                                {{ option }}
                            </ButtonComponent>
                            <input
                                v-model="lineQuery"
                                type="text"
                                placeholder="Search lines..."
                                class="placeholder-primary/60 outline-hidden border-accent bg-primary text-primary-content block w-48 rounded-md border px-2 py-1 text-sm" />
                        </div>
                    </div>
                    <div
                        v-if="retranslateMessage"
                        class="mb-2 text-sm"
                        :class="retranslateFailed ? 'text-danger' : 'text-primary-content/70'">
                        {{ retranslateMessage }}
                    </div>
                    <div class="table-head hidden md:grid md:grid-cols-12">
                        <div class="col-span-1 px-4 py-2">#</div>
                        <div class="col-span-4 px-4 py-2">Source</div>
                        <div class="col-span-5 px-4 py-2">Target</div>
                        <div class="col-span-2 px-4 py-2">Service</div>
                    </div>
                    <EmptyState v-if="!visibleLines.length">No lines to show.</EmptyState>
                    <div class="max-h-96 overflow-y-auto">
                        <div
                            v-for="line in visibleLines"
                            :key="line.position"
                            class="data-row grid grid-cols-1 gap-1 duration-500 last:border-b-0 md:grid-cols-12 md:gap-0"
                            :class="
                                line.position === latestPosition
                                    ? 'bg-accent/10'
                                    : line.position === latestPosition - 1
                                      ? 'bg-accent/5'
                                      : ''
                            ">
                            <div
                                class="text-primary-content flex items-center gap-2 px-4 py-2 text-xs md:col-span-1">
                                <CheckboxComponent
                                    v-if="retranslatable"
                                    :model-value="selectedPositions.has(line.position)"
                                    @click="(event: MouseEvent) => toggleSelected(line, event)" />
                                {{ line.position }}
                            </div>
                            <div class="text-primary-content px-4 py-2 text-sm md:col-span-4">
                                {{ line.source }}
                                <div
                                    v-if="line.startTime != null && line.endTime != null"
                                    class="text-primary-content/50 mt-1 text-xs">
                                    {{ formatCueTime(line.startTime) }} -
                                    {{ formatCueTime(line.endTime) }}
                                </div>
                            </div>
                            <div class="text-primary-content px-4 py-2 text-sm md:col-span-5">
                                <template v-if="line.proofreadChanged && line.previousTarget">
                                    <div>
                                        <template
                                            v-for="(part, index) in diffParts(line, DIFF_PART.ADDED)"
                                            :key="index">
                                            <mark
                                                v-if="part.type === DIFF_PART.ADDED"
                                                class="rounded-sm bg-success/30 text-inherit"
                                                >{{ part.text }}</mark
                                            >
                                            <template v-else>{{ part.text }}</template>
                                        </template>
                                    </div>
                                    <div class="text-primary-content/60 mt-1 text-xs">
                                        <template
                                            v-for="(part, index) in diffParts(line, DIFF_PART.REMOVED)"
                                            :key="index">
                                            <mark
                                                v-if="part.type === DIFF_PART.REMOVED"
                                                class="rounded-sm bg-danger/30 text-inherit line-through"
                                                >{{ part.text }}</mark
                                            >
                                            <template v-else>{{ part.text }}</template>
                                        </template>
                                    </div>
                                </template>
                                <template v-else>{{ line.target }}</template>
                            </div>
                            <div
                                class="text-primary-content/70 flex items-center justify-between gap-2 px-4 py-2 text-xs md:col-span-2">
                                <span class="truncate">{{ line.service ?? 'unknown' }}</span>
                                <div class="flex shrink-0 items-center gap-2">
                                    <button
                                        v-if="editable"
                                        title="Edit this line"
                                        aria-label="Edit this line"
                                        class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                                        @click="startEdit(line)">
                                        <PenIcon class="h-4 w-4" />
                                    </button>
                                    <button
                                        v-if="proofreadable"
                                        :disabled="proofreadState[line.position]?.loading"
                                        title="Proofread this line"
                                        aria-label="Proofread this line"
                                        class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors disabled:cursor-not-allowed disabled:opacity-50"
                                        @click="requestProofread(line)">
                                        <LoaderCircleIcon
                                            v-if="proofreadState[line.position]?.loading"
                                            class="h-4 w-4 animate-spin" />
                                        <SearchIcon v-else class="h-4 w-4" />
                                    </button>
                                </div>
                            </div>
                            <div
                                v-if="showProofreadPanel(line.position)"
                                class="bg-accent/5 px-4 py-2 text-sm md:col-span-12">
                                <div class="flex flex-col gap-2 md:ml-auto md:w-1/2">
                                    <template
                                        v-if="proofreadState[line.position].draft !== undefined">
                                        <span class="font-semibold">Edit translation</span>
                                        <TextAreaComponent
                                            class="w-full"
                                            :model-value="proofreadState[line.position].draft ?? ''"
                                            :rows="2"
                                            @update:model-value="
                                                (value: string) => updateDraft(line, value)
                                            " />
                                        <div class="flex items-center justify-end gap-3">
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="
                                                    applyLine(
                                                        line,
                                                        proofreadState[line.position].draft,
                                                        PROOFREAD_LINE_ORIGIN.MANUAL
                                                    )
                                                ">
                                                <CheckMarkIcon class="mr-1 h-4 w-4" />
                                                Accept
                                            </ButtonComponent>
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="dismissProofread(line)">
                                                <TimesCircleIcon class="mr-1 h-4 w-4" />
                                                Cancel
                                            </ButtonComponent>
                                        </div>
                                    </template>
                                    <template v-else-if="proofreadState[line.position].suggestion">
                                        <span class="font-semibold">Proofread suggestion</span>
                                        <span>{{ proofreadState[line.position].suggestion }}</span>
                                        <div class="flex items-center justify-end gap-3">
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="
                                                    applyLine(
                                                        line,
                                                        proofreadState[line.position].suggestion,
                                                        PROOFREAD_LINE_ORIGIN.PROOFREAD
                                                    )
                                                ">
                                                <CheckMarkIcon class="mr-1 h-4 w-4" />
                                                Apply
                                            </ButtonComponent>
                                            <ButtonComponent
                                                variant="ghost"
                                                size="xs"
                                                @click="dismissProofread(line)">
                                                <TimesCircleIcon class="mr-1 h-4 w-4" />
                                                Dismiss
                                            </ButtonComponent>
                                        </div>
                                    </template>
                                    <span
                                        v-else-if="proofreadState[line.position].error"
                                        class="text-danger">
                                        {{ proofreadState[line.position].error }}
                                    </span>
                                </div>
                            </div>
                        </div>
                    </div>
                </template>
            </CardComponent>
        </div>

        <EmptyState v-else>Not Found</EmptyState>
    </div>
</template>

<script setup lang="ts">
import { ref, reactive, computed, onMounted, onUnmounted } from 'vue'
import { useRouter } from 'vue-router'
import {
    Hub,
    ITranslationRequestDetail,
    ITranslationRequestEvent,
    ITranslationRequestEvents,
    IRequestProgress,
    ILineTranslated,
    ILineProofread,
    ISubtitleLineComparison,
    ProofreadLineOrigin,
    PROOFREAD_LINE_ORIGIN,
    TRANSLATION_JOB_TYPE,
    TRANSLATION_STATUS
} from '@/ts'
import { useSignalR } from '@/composables/useSignalR'
import { formatDateTime, formatDuration } from '@/utils/date'
import { LINE_FILTER, LineFilter, filterLines } from '@/utils/lineFilter'
import { isUntranslated } from '@/utils/untranslatedLines'
import { formatCueTime } from '@/utils/cueTime'
import { ITranslationRun, buildPhases, buildRuns } from '@/utils/translationRuns'
import { DIFF_PART, DiffPartType, IDiffPart, diffWords } from '@/utils/wordDiff'
import services from '@/services'
import useTranslationRequestStore from '@/store/translationRequest'
import TranslationStatus from '@/components/common/TranslationStatus.vue'
import TranslationProgress from '@/components/common/TranslationProgress.vue'
import BadgeComponent from '@/components/common/BadgeComponent.vue'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import EmptyState from '@/components/common/EmptyState.vue'
import CardComponent from '@/components/common/CardComponent.vue'
import CheckboxComponent from '@/components/common/CheckboxComponent.vue'
import TextAreaComponent from '@/components/common/TextAreaComponent.vue'
import LoaderCircleIcon from '@/components/icons/LoaderCircleIcon.vue'
import ArrowLeft from '@/components/icons/ArrowLeft.vue'
import PenIcon from '@/components/icons/PenIcon.vue'
import SearchIcon from '@/components/icons/SearchIcon.vue'
import CheckMarkIcon from '@/components/icons/CheckMarkIcon.vue'
import TimesCircleIcon from '@/components/icons/TimesCircleIcon.vue'

const props = defineProps<{
    id: string
}>()

interface IProofreadLineState {
    loading: boolean
    suggestion?: string
    draft?: string
    error?: string
}

const router = useRouter()
const signalR = useSignalR()
const translationRequestStore = useTranslationRequestStore()

const detail = ref<ITranslationRequestDetail | null>(null)
const loading = ref(true)
const progress = ref(0)
const hubConnection = ref<Hub>()
const latestPosition = ref<number>(0)
const proofreadState = reactive<Record<number, IProofreadLineState>>({})

const now = ref(Date.now())
let clock: ReturnType<typeof setInterval> | undefined

const runs = computed(() => buildRuns(detail.value?.events ?? [], now.value))

function eventOffset(run: ITranslationRun, event: ITranslationRequestEvent) {
    return Date.parse(event.createdAt) - Date.parse(run.start)
}

const phases = computed(() => buildPhases(runs.value))

const reversedLines = computed(() => (detail.value ? [...detail.value.lines].reverse() : []))

const lineFilterOptions = Object.values(LINE_FILTER)
const lineFilter = ref<LineFilter>(LINE_FILTER.ALL)
const lineQuery = ref('')

const visibleLines = computed(() =>
    filterLines(reversedLines.value, lineFilter.value, lineQuery.value, selectedPositions)
)

function diffParts(line: ISubtitleLineComparison, side: DiffPartType): IDiffPart[] {
    const hidden = side === DIFF_PART.ADDED ? DIFF_PART.REMOVED : DIFF_PART.ADDED
    return diffWords(line.previousTarget ?? '', line.target).filter((part) => part.type !== hidden)
}

const editable = computed(
    () =>
        detail.value?.status === TRANSLATION_STATUS.COMPLETED && !!detail.value?.translatedSubtitle
)

const retranslatable = computed(
    () =>
        (detail.value?.status === TRANSLATION_STATUS.COMPLETED ||
            detail.value?.status === TRANSLATION_STATUS.FAILED) &&
        !!detail.value?.translatedSubtitle
)

const untranslatedPositions = computed(() =>
    (detail.value?.lines ?? [])
        .filter((line) => isUntranslated(line.source, line.target))
        .map((line) => line.position)
)

const selectedPositions = reactive(new Set<number>())
const retranslating = ref(false)
const retranslateMessage = ref('')
const retranslateFailed = ref(false)
let lastSelectedPosition: number | null = null

function toggleSelected(line: ISubtitleLineComparison, event: MouseEvent) {
    const select = !selectedPositions.has(line.position)
    const ordered = visibleLines.value
    const anchor = ordered.findIndex((entry) => entry.position === lastSelectedPosition)
    const current = ordered.findIndex((entry) => entry.position === line.position)
    const range =
        event.shiftKey && anchor !== -1
            ? ordered.slice(Math.min(anchor, current), Math.max(anchor, current) + 1)
            : [line]
    for (const entry of range) {
        if (select) {
            selectedPositions.add(entry.position)
        } else {
            selectedPositions.delete(entry.position)
        }
    }
    lastSelectedPosition = line.position
}

async function retranslatePositions(positions: number[]) {
    if (!detail.value || positions.length === 0) {
        return
    }
    retranslating.value = true
    retranslateMessage.value = ''
    retranslateFailed.value = false
    try {
        await services.translationRequest.retranslate<string>(detail.value.id, positions)
        selectedPositions.clear()
        detail.value.status = TRANSLATION_STATUS.PENDING
        await refreshEvents()
    } catch (error) {
        const response = error as { data?: unknown } | undefined
        retranslateFailed.value = true
        retranslateMessage.value =
            typeof response?.data === 'string' ? response.data : 'Could not queue the re-translate'
    } finally {
        retranslating.value = false
    }
}

function retranslateSelected() {
    return retranslatePositions([...selectedPositions])
}

const proofreadable = computed(() => editable.value && translationRequestStore.proofreadSupported)

const showProgress = computed(() => {
    if (!detail.value) {
        return false
    }
    const status = detail.value.status
    return status === TRANSLATION_STATUS.INPROGRESS || status === TRANSLATION_STATUS.COMPLETED
})

const isRunning = computed(() => detail.value?.status === TRANSLATION_STATUS.INPROGRESS)

const lineCount = computed(() => {
    if (!isRunning.value || !detail.value?.totalLines) {
        return ''
    }
    return `${detail.value.processedLines ?? 0} / ${detail.value.totalLines} lines`
})

const linesTitle = computed(() => {
    const total = detail.value?.totalLines
    if (!isRunning.value || detail.value?.jobType !== TRANSLATION_JOB_TYPE.TRANSLATION || !total) {
        return 'Translated Lines'
    }
    const processed = detail.value?.processedLines ?? 0
    return `Translated Lines: ${processed} of ${total}, ${total - processed} left`
})

const displayProgress = computed(() =>
    detail.value?.status === TRANSLATION_STATUS.COMPLETED ? 100 : progress.value
)

const refreshEvents = async () => {
    if (!detail.value) {
        return
    }
    try {
        const response = await services.translationRequest.getEvents<ITranslationRequestEvents>(
            detail.value.id
        )
        detail.value.events = response.events
        detail.value.status = response.status
        detail.value.completedAt = response.completedAt
        detail.value.errorMessage = response.errorMessage
        detail.value.processedLines = response.processedLines ?? null
        detail.value.totalLines = response.totalLines ?? null
        progress.value = response.progress
    } catch {
        return
    }
}

const handleProgress = (requestProgress: IRequestProgress) => {
    if (detail.value && requestProgress.id === detail.value.id) {
        const statusChanged = detail.value.status !== requestProgress.status
        detail.value.status = requestProgress.status
        detail.value.jobType = requestProgress.jobType
        detail.value.processedLines = requestProgress.processedLines
        detail.value.totalLines = requestProgress.totalLines
        progress.value = requestProgress.progress
        if (requestProgress.completedAt) {
            detail.value.completedAt = requestProgress.completedAt
        }
        if (requestProgress.errorMessage) {
            detail.value.errorMessage = requestProgress.errorMessage
        }
        if (requestProgress.stackTrace) {
            detail.value.stackTrace = requestProgress.stackTrace
        }
        if (statusChanged) {
            refreshEvents()
        }
    }
}

const handleLineTranslated = (line: ILineTranslated) => {
    if (detail.value && line.id === detail.value.id) {
        const existing = detail.value.lines.find((entry) => entry.position === line.position)
        if (existing) {
            existing.source = line.source
            existing.target = line.target
            existing.service = line.service ?? null
            existing.proofreadChanged = false
            existing.previousTarget = null
        } else {
            detail.value.lines.push({
                position: line.position,
                source: line.source,
                target: line.target,
                service: line.service ?? null
            })
        }
        latestPosition.value = line.position
    }
}

const handleLineProofread = (line: ILineProofread) => {
    if (detail.value && line.id === detail.value.id) {
        const target = detail.value.lines.find((entry) => entry.position === line.position)
        if (target) {
            target.target = line.target
            target.proofreadChanged = line.proofreadChanged
            target.previousTarget = line.previousTarget ?? target.previousTarget
            if (line.service) {
                target.service = line.service
            }
        }
        delete proofreadState[line.position]
    }
}

async function requestProofread(line: ISubtitleLineComparison) {
    if (!detail.value) {
        return
    }
    proofreadState[line.position] = { loading: true }
    try {
        const suggestion = await services.translate.proofreadLine<string>({
            sourceLine: line.source,
            translatedLine: line.target,
            sourceLanguage: detail.value.sourceLanguage,
            targetLanguage: detail.value.targetLanguage
        })
        proofreadState[line.position] = { loading: false, suggestion }
    } catch {
        proofreadState[line.position] = {
            loading: false,
            error: 'Proofreading is not available for this line'
        }
    }
}

function showProofreadPanel(position: number) {
    const state = proofreadState[position]
    if (!state) {
        return false
    }
    return state.draft !== undefined || !!state.suggestion || !!state.error
}

function startEdit(line: ISubtitleLineComparison) {
    proofreadState[line.position] = { loading: false, draft: line.target }
}

function updateDraft(line: ISubtitleLineComparison, value: string) {
    const state = proofreadState[line.position]
    if (state) {
        state.draft = value
    }
}

async function applyLine(
    line: ISubtitleLineComparison,
    target: string | undefined,
    origin: ProofreadLineOrigin
) {
    if (!detail.value || !target) {
        return
    }
    try {
        await translationRequestStore.applyProofreadLine({
            id: detail.value.id,
            position: line.position,
            target,
            origin
        })
    } catch (error) {
        const response = error as { status?: number; data?: unknown } | undefined
        proofreadState[line.position] = {
            loading: false,
            error:
                response?.status === 409 && typeof response.data === 'string'
                    ? response.data
                    : 'Could not apply the change'
        }
        return
    }
    line.target = target
    delete proofreadState[line.position]
}

function dismissProofread(line: ISubtitleLineComparison) {
    delete proofreadState[line.position]
}

const loadDetail = async () => {
    try {
        detail.value = await services.translationRequest.get<ITranslationRequestDetail>(
            Number(props.id)
        )
        progress.value = detail.value.progress ?? 0
        if (!detail.value.lines) {
            detail.value.lines = []
        }
    } catch {
        detail.value = null
    } finally {
        loading.value = false
    }
}

onMounted(async () => {
    await loadDetail()

    clock = setInterval(() => {
        if (runs.value.some((run) => !run.end)) {
            now.value = Date.now()
        }
    }, 1000)

    await translationRequestStore.fetchProofreadStatus()

    hubConnection.value = await signalR.connect(
        'TranslationRequests',
        '/signalr/TranslationRequests'
    )
    await hubConnection.value.joinGroup({ group: 'TranslationRequests' })
    hubConnection.value.on('RequestProgress', handleProgress)
    hubConnection.value.on('LineTranslated', handleLineTranslated)
    hubConnection.value.on('LineProofread', handleLineProofread)
    hubConnection.value.onReconnected(loadDetail)
})

onUnmounted(async () => {
    clearInterval(clock)
    hubConnection.value?.off('RequestProgress', handleProgress)
    hubConnection.value?.off('LineTranslated', handleLineTranslated)
    hubConnection.value?.off('LineProofread', handleLineProofread)
    hubConnection.value?.offReconnected(loadDetail)
})
</script>
