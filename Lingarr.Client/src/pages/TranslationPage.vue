<template>
    <div class="w-full">
        <!-- Search and Filters -->
        <div class="flex flex-wrap items-center justify-between gap-2 bg-tertiary p-4">
            <SearchComponent v-model="filter" />
            <div
                class="flex w-full flex-col gap-2 md:w-fit md:flex-row md:justify-between md:space-x-2">
                <button
                    v-if="isSelectMode"
                    class="hover:text-primary-content/50 cursor-pointer rounded-md border border-accent px-2 py-1 text-primary-content transition-colors"
                    @click="handleDelete">
                    Delete ({{ translationRequestStore.selectedRequests.length }})
                </button>
                <button
                    class="hover:text-primary-content/50 cursor-pointer rounded-md border border-accent px-2 py-1 text-primary-content transition-colors"
                    @click="toggleSelectMode">
                    {{ isSelectMode ? 'Cancel' : 'Select' }}
                </button>
                <div class="flex flex-wrap items-center gap-2">
                    <SortControls
                        v-model="filter"
                        :options="[
                            {
                                label: 'Sort by Added',
                                value: 'CreatedAt'
                            },
                            {
                                label: 'Sort by Completed',
                                value: 'CompletedAt'
                            },
                            {
                                label: 'Sort by Title',
                                value: 'Title'
                            }
                        ]" />
                    <ReloadComponent @toggle:update="translationRequestStore.fetch()" />
                </div>
            </div>
            <div class="flex w-full flex-wrap items-center justify-between gap-2">
                <StatusFilterChips
                    :model-value="filter.statuses"
                    :options="STATUS_OPTIONS"
                    @update:model-value="updateStatuses" />
                <div class="flex flex-wrap items-center gap-3 text-sm">
                    <span
                        v-if="translationRequestStore.queue?.paused"
                        class="rounded-md border border-accent bg-secondary px-2 py-0.5 font-semibold">
                        Queue paused
                    </span>
                    <span v-if="queueSummary" class="text-primary-content/70">
                        {{ queueSummary }}
                    </span>
                    <button
                        v-if="translationRequestStore.queue"
                        class="hover:text-primary-content/50 cursor-pointer rounded-md border border-accent px-2 py-1 text-primary-content transition-colors"
                        @click="translationRequestStore.toggleQueuePaused()">
                        {{ translationRequestStore.queue.paused ? 'Resume queue' : 'Pause queue' }}
                    </button>
                </div>
            </div>
        </div>

        <div class="w-full px-4">
            <div class="table-head hidden xl:grid xl:grid-cols-16">
                <div class="col-span-4 px-4 py-2">Title</div>
                <div class="col-span-1 px-4 py-2">Source</div>
                <div class="col-span-1 px-4 py-2">Target</div>
                <div class="col-span-2 px-4 py-2">Status</div>
                <div class="px-4 py-2" :class="isSelectMode ? 'col-span-1' : 'col-span-2'">
                    Progress
                </div>
                <div class="col-span-1 px-4 py-2">Proofread</div>
                <div class="col-span-2 px-4 py-2">Time</div>
                <div class="col-span-1 px-4 py-2">Completed</div>
                <div class="col-span-2"></div>
                <div
                    v-if="isSelectMode"
                    class="col-span-1 flex items-center justify-center px-4 py-2">
                    <CheckboxComponent
                        :model-value="translationRequestStore.selectAll"
                        @change="translationRequestStore.toggleSelectAll()" />
                </div>
            </div>
            <div
                v-for="item in translationRequests.items"
                :key="item.id"
                class="data-row hover-row flex flex-wrap items-center gap-x-3 gap-y-2 py-3 xl:grid xl:grid-cols-16 xl:gap-0 xl:py-0">
                <div
                    class="flex w-full min-w-0 flex-wrap-reverse items-center gap-2 xl:col-span-4 xl:w-auto xl:flex-nowrap xl:px-4 xl:py-2">
                    <router-link
                        v-if="item.mediaType === MEDIA_TYPE.EPISODE"
                        v-show-title
                        :to="{ name: 'translation-detail', params: { id: item.id } }"
                        class="block min-w-0 grow cursor-help"
                        :title="item.title">
                        {{ item.title }}
                    </router-link>
                    <router-link
                        v-else
                        :to="{ name: 'translation-detail', params: { id: item.id } }"
                        class="block min-w-0 grow truncate"
                        :title="item.title">
                        {{ item.title }}
                    </router-link>
                    <span class="ml-auto flex flex-none items-center gap-2 xl:hidden">
                        <TranslationAction
                            :item="item"
                            :on-action="(action) => handleAction(item, action)" />
                        <CheckboxComponent
                            v-if="isSelectMode"
                            :model-value="
                                translationRequestStore.selectedRequests.some(
                                    (request) => request.id === item.id
                                )
                            "
                            @change="translationRequestStore.toggleSelect(item)" />
                    </span>
                </div>
                <div class="flex items-center xl:col-span-1 xl:px-4 xl:py-2">
                    <BadgeComponent classes="text-primary-content border-accent bg-secondary">
                        {{ item.sourceLanguage.toUpperCase() }}
                    </BadgeComponent>
                </div>
                <div class="flex items-center gap-2 xl:col-span-1 xl:px-4 xl:py-2">
                    <span class="text-primary-content/50 xl:hidden">→</span>
                    <BadgeComponent classes="text-primary-content border-accent bg-secondary">
                        {{ item.targetLanguage.toUpperCase() }}
                    </BadgeComponent>
                </div>
                <div
                    class="flex w-full min-w-0 flex-col justify-center xl:col-span-2 xl:w-auto xl:px-4 xl:py-2">
                    <TranslationStatus :translation-status="item.status" :job-type="item.jobType" />
                    <span
                        v-if="item.status === TRANSLATION_STATUS.PENDING && item.queuePosition"
                        class="help-text">
                        #{{ item.queuePosition }} in queue
                    </span>
                    <router-link
                        v-if="item.status === TRANSLATION_STATUS.FAILED && item.errorMessage"
                        :to="{ name: 'translation-detail', params: { id: item.id } }"
                        class="text-primary-content/70 block truncate text-xs hover:underline"
                        :title="item.errorMessage">
                        {{ getFirstLine(item.errorMessage) }}
                    </router-link>
                </div>
                <div
                    class="items-center xl:flex xl:px-4 xl:py-2"
                    :class="[
                        isSelectMode ? 'xl:col-span-1' : 'xl:col-span-2',
                        item.status === TRANSLATION_STATUS.INPROGRESS
                            ? 'flex w-full xl:w-auto'
                            : 'hidden'
                    ]">
                    <div
                        v-if="item.status === TRANSLATION_STATUS.INPROGRESS"
                        class="flex w-full flex-col gap-1">
                        <TranslationProgress :progress="item.progress ?? 0" />
                        <span class="help-text">
                            {{ item.progress ?? 0 }}%
                            <template v-if="item.totalLines">
                                · {{ item.processedLines ?? 0 }} / {{ item.totalLines }} lines
                            </template>
                        </span>
                    </div>
                </div>
                <div
                    :class="item.proofreadCheckedLines ? 'flex' : 'hidden xl:flex'"
                    class="w-full items-center gap-2 xl:col-span-1 xl:w-auto xl:px-4 xl:py-2">
                    <ProofreadScore
                        :changed-lines="item.proofreadChangedLines"
                        :checked-lines="item.proofreadCheckedLines" />
                    <span
                        class="text-primary-content/50 text-xs font-semibold tracking-wide uppercase xl:hidden">
                        Proofread
                    </span>
                </div>
                <div
                    :class="getRequestTime(item, now) ? 'flex' : 'hidden xl:flex'"
                    class="w-full items-center gap-2 text-sm xl:col-span-2 xl:w-auto xl:px-4 xl:py-2">
                    <span v-if="getRequestTime(item, now)" class="whitespace-nowrap">
                        {{ getRequestTime(item, now) }}
                    </span>
                    <span
                        class="text-primary-content/50 text-xs font-semibold tracking-wide uppercase xl:hidden">
                        Time
                    </span>
                </div>
                <div
                    :class="item.completedAt ? 'flex' : 'hidden xl:flex'"
                    class="w-full items-center gap-2 xl:col-span-1 xl:w-auto xl:px-4 xl:py-2">
                    <TranslationCompletedAt
                        v-if="item.completedAt"
                        :completed-at="item.completedAt" />
                    <span
                        class="text-primary-content/50 text-xs font-semibold tracking-wide uppercase xl:hidden">
                        Completed
                    </span>
                </div>
                <div
                    class="hidden items-center justify-between xl:col-span-2 xl:flex xl:justify-end xl:py-2">
                    <div class="flex items-center justify-center gap-1">
                        <TranslationAction
                            :item="item"
                            :on-action="(action) => handleAction(item, action)" />
                    </div>
                </div>
                <div
                    v-if="isSelectMode"
                    class="hidden items-center justify-center py-2 xl:col-span-1 xl:flex xl:px-4">
                    <CheckboxComponent
                        :model-value="
                            translationRequestStore.selectedRequests.some(
                                (request) => request.id === item.id
                            )
                        "
                        @change="translationRequestStore.toggleSelect(item)" />
                </div>
            </div>
            <EmptyState v-if="!translationRequests.items.length">No translations match the current filters.</EmptyState>
        </div>
        <PaginationComponent
            v-if="translationRequests.totalCount"
            v-model="filter"
            :total-count="translationRequests.totalCount"
            :page-size="translationRequests.pageSize" />
    </div>
</template>

<script setup lang="ts">
import { ref, onMounted, onUnmounted, ComputedRef, computed, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
    Hub,
    IOptions,
    IPagedResult,
    ITranslationRequest,
    ITranslationRequestFilter,
    MEDIA_TYPE,
    TRANSLATION_ACTIONS,
    TRANSLATION_STATUS,
    TranslationStatus as TranslationStatusValue
} from '@/ts'
import useTranslationRequestStore from '@/store/translationRequest'
import { useSignalR } from '@/composables/useSignalR'
import useDebounce from '@/composables/useDebounce'
import EmptyState from '@/components/common/EmptyState.vue'
import PaginationComponent from '@/components/common/PaginationComponent.vue'
import SortControls from '@/components/common/SortControls.vue'
import SearchComponent from '@/components/common/SearchComponent.vue'
import ReloadComponent from '@/components/common/ReloadComponent.vue'
import TranslationStatus from '@/components/common/TranslationStatus.vue'
import TranslationProgress from '@/components/common/TranslationProgress.vue'
import TranslationAction from '@/components/common/TranslationAction.vue'
import TranslationCompletedAt from '@/components/common/TranslationCompletedAt.vue'
import BadgeComponent from '@/components/common/BadgeComponent.vue'
import CheckboxComponent from '@/components/common/CheckboxComponent.vue'
import ProofreadScore from '@/components/common/ProofreadScore.vue'
import StatusFilterChips from '@/components/common/StatusFilterChips.vue'
import {
    filterToQuery,
    formatCompactDuration,
    getFirstLine,
    getRequestTime,
    queryToFilter
} from '@/utils/translationRequest'

const STATUS_OPTIONS: IOptions[] = [
    { label: 'Pending', value: TRANSLATION_STATUS.PENDING },
    { label: 'In progress', value: TRANSLATION_STATUS.INPROGRESS },
    { label: 'Completed', value: TRANSLATION_STATUS.COMPLETED },
    { label: 'Failed', value: TRANSLATION_STATUS.FAILED },
    { label: 'Cancelled', value: TRANSLATION_STATUS.CANCELLED },
    { label: 'Interrupted', value: TRANSLATION_STATUS.INTERRUPTED }
]
const CLOCK_INTERVAL_MS = 10000
const QUEUE_REFRESH_INTERVAL_MS = 30000
const CHANGE_REFETCH_DELAY_MS = 500

const signalR = useSignalR()
const route = useRoute()
const router = useRouter()
const now = ref(Date.now())
const hubConnection = ref<Hub>()
const translationRequestStore = useTranslationRequestStore()

const translationRequests: ComputedRef<IPagedResult<ITranslationRequest>> = computed(
    () => translationRequestStore.getTranslationRequests
)

const filter: ComputedRef<ITranslationRequestFilter> = computed({
    get: () => translationRequestStore.filter,
    set: useDebounce((value: ITranslationRequestFilter) => {
        translationRequestStore.setFilter(value)
    }, 300)
})

async function handleAction(translationRequest: ITranslationRequest, action: TRANSLATION_ACTIONS) {
    switch (action) {
        case TRANSLATION_ACTIONS.CANCEL:
            return await translationRequestStore.cancel(translationRequest)
        case TRANSLATION_ACTIONS.REMOVE:
            return await translationRequestStore.remove(translationRequest)
        case TRANSLATION_ACTIONS.RETRY:
            return await translationRequestStore.retry(translationRequest)
        case TRANSLATION_ACTIONS.RESUME:
            return await translationRequestStore.resume(translationRequest)
        case TRANSLATION_ACTIONS.PROOFREAD:
            return await translationRequestStore.proofread(translationRequest)
        case TRANSLATION_ACTIONS.RUN_NEXT:
            return await translationRequestStore.runNext(translationRequest)
        default:
            console.error('unknown translation request action: ' + action)
    }
}

const updateStatuses = (statuses: string[]) => {
    translationRequestStore.setFilter({
        ...translationRequestStore.filter,
        statuses: statuses as TranslationStatusValue[]
    })
}

const queueSummary = computed(() => {
    const queue = translationRequestStore.queue
    if (!queue || queue.pendingCount + queue.inProgressCount === 0) {
        return ''
    }
    const counts = `${queue.inProgressCount} running, ${queue.pendingCount} pending`
    return queue.estimatedSecondsRemaining === null
        ? counts
        : `${counts} · about ${formatCompactDuration(queue.estimatedSecondsRemaining * 1000)} left`
})

const refetch = () => {
    translationRequestStore.fetch()
    translationRequestStore.fetchQueue()
}

const refetchOnChange = useDebounce(refetch, CHANGE_REFETCH_DELAY_MS)
const setQueuePaused = (paused: boolean) => translationRequestStore.setQueuePaused(paused)

let clockTimer: ReturnType<typeof setInterval> | undefined
let queueTimer: ReturnType<typeof setInterval> | undefined

const routeQuery = () => JSON.stringify(Object.entries(route.query).sort())
const filterQuery = (value: ITranslationRequestFilter) =>
    JSON.stringify(Object.entries(filterToQuery(value)).sort())

watch(
    () => route.query,
    () => {
        if (routeQuery() !== filterQuery(translationRequestStore.filter)) {
            translationRequestStore.applyFilter(queryToFilter(route.query))
        }
    }
)

watch(
    () => translationRequestStore.filter,
    (value, previous) => {
        if (routeQuery() === filterQuery(value)) {
            return
        }
        const navigate =
            value.searchQuery !== previous.searchQuery ? router.replace : router.push
        navigate({ query: filterToQuery(value) })
    }
)

onMounted(async () => {
    clockTimer = setInterval(() => (now.value = Date.now()), CLOCK_INTERVAL_MS)
    queueTimer = setInterval(() => translationRequestStore.fetchQueue(), QUEUE_REFRESH_INTERVAL_MS)
    await translationRequestStore.applyFilter(queryToFilter(route.query))
    translationRequestStore.fetchQueue()
    await translationRequestStore.fetchProofreadStatus()
    hubConnection.value = await signalR.connect(
        'TranslationRequests',
        '/signalr/TranslationRequests'
    )

    await hubConnection.value.joinGroup({ group: 'TranslationRequests' })
    hubConnection.value.on('RequestProgress', translationRequestStore.updateProgress)
    hubConnection.value.on('RequestsChanged', refetchOnChange)
    hubConnection.value.on('QueuePaused', setQueuePaused)
    hubConnection.value.onReconnected(refetch)
})

onUnmounted(async () => {
    clearInterval(clockTimer)
    clearInterval(queueTimer)
    hubConnection.value?.off('RequestsChanged', refetchOnChange)
    hubConnection.value?.off('QueuePaused', setQueuePaused)
    hubConnection.value?.off('RequestProgress', translationRequestStore.updateProgress)
    hubConnection.value?.offReconnected(refetch)
})

const isSelectMode = ref(false)

const toggleSelectMode = () => {
    isSelectMode.value = !isSelectMode.value
    if (!isSelectMode.value) {
        translationRequestStore.clearSelection()
    }
}

const handleDelete = async () => {
    for (const request of translationRequestStore.getSelectedRequests) {
        await translationRequestStore.remove(request)
    }
    translationRequestStore.clearSelection()
    translationRequestStore.fetch()
}
</script>
