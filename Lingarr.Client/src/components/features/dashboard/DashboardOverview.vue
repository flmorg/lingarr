<template>
    <div class="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <CardComponent title="Active Queue">
            <template #content>
                <div v-if="!overview" class="text-primary-content">Loading...</div>
                <template v-else>
                    <EmptyState v-if="overview.inProgress.length === 0">
                        Nothing is being translated
                    </EmptyState>
                    <div
                        v-for="request in overview.inProgress"
                        :key="request.id"
                        class="space-y-1">
                        <router-link
                            :to="{ name: 'translation-detail', params: { id: request.id } }"
                            class="block truncate font-medium text-primary-content hover:underline">
                            {{ request.title }}
                        </router-link>
                        <div class="flex items-center gap-3">
                            <TranslationProgress :progress="request.progress" />
                            <span class="text-secondary-content/80 shrink-0 text-xs">
                                {{ request.processedLines ?? 0 }} / {{ request.totalLines ?? '?' }}
                                lines
                            </span>
                        </div>
                    </div>
                    <div class="text-secondary-content/80 text-sm">
                        {{ overview.pendingCount }} pending
                    </div>
                </template>
            </template>
        </CardComponent>

        <CardComponent title="Recent Failures">
            <template #content>
                <EmptyState v-if="overview && overview.recentFailures.length === 0">
                    No failed requests
                </EmptyState>
                <router-link
                    v-for="failure in overview?.recentFailures ?? []"
                    :key="failure.id"
                    :to="{ name: 'translation-detail', params: { id: failure.id } }"
                    class="block rounded border border-accent/30 p-2 hover-row">
                    <div class="flex items-center justify-between gap-2">
                        <span class="truncate font-medium text-primary-content">
                            {{ failure.title }}
                        </span>
                        <span class="text-secondary-content/80 shrink-0 text-xs">
                            {{ formatRelativeTime(failure.failedAt) }}
                        </span>
                    </div>
                    <div class="truncate text-xs text-danger">
                        {{ failure.error ?? 'No error message' }}
                    </div>
                </router-link>
            </template>
        </CardComponent>

        <CardComponent title="Service State">
            <template #content>
                <div
                    v-for="service in overview?.services ?? []"
                    :key="service.id"
                    class="space-y-1 rounded border border-accent/30 p-2">
                    <div class="flex items-center justify-between gap-2">
                        <span class="truncate font-medium text-primary-content">
                            {{ service.name }}
                        </span>
                        <span class="text-secondary-content/80 shrink-0 text-xs">
                            {{ service.provider }}
                        </span>
                    </div>
                    <div class="text-sm" :class="reachableClass(service.reachable)">
                        Reachable: {{ yesNo(service.reachable) }}
                        <span v-if="service.error" class="text-xs">({{ service.error }})</span>
                    </div>
                    <template v-if="service.model">
                        <div class="text-sm" :class="reachableClass(service.modelListed)">
                            Model {{ service.model }} listed: {{ yesNo(service.modelListed) }}
                        </div>
                        <div
                            v-if="service.modelLoaded !== null"
                            class="text-sm"
                            :class="reachableClass(service.modelLoaded)">
                            Model loaded: {{ yesNo(service.modelLoaded) }}
                        </div>
                    </template>
                </div>
            </template>
        </CardComponent>
    </div>
</template>

<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue'
import { IDashboardOverview, IRequestProgress, Hub } from '@/ts'
import { useSignalR } from '@/composables/useSignalR'
import { useDebounce } from '@/composables/useDebounce'
import services from '@/services'
import { applyRequestProgress } from '@/utils/dashboard'
import { formatRelativeTime } from '@/utils/date'
import EmptyState from '@/components/common/EmptyState.vue'
import CardComponent from '@/components/common/CardComponent.vue'
import TranslationProgress from '@/components/common/TranslationProgress.vue'

const REFETCH_INTERVAL_MS = 30000

const signalR = useSignalR()
const overview = ref<IDashboardOverview | null>(null)
const hubConnection = ref<Hub | null>(null)
let interval: ReturnType<typeof setInterval> | null = null

const yesNo = (value: boolean | null): string => {
    if (value === null) {
        return 'unknown'
    }
    return value ? 'yes' : 'no'
}

const reachableClass = (value: boolean | null): string => {
    if (value === null) {
        return 'text-secondary-content/80'
    }
    return value ? 'text-success' : 'text-danger'
}

const fetchOverview = async (): Promise<void> => {
    try {
        overview.value = await services.dashboard.getOverview()
    } catch (error) {
        console.error('Failed to load dashboard overview', error)
    }
}

const scheduleFetch = useDebounce(fetchOverview, 500)

const onRequestProgress = (progress: IRequestProgress): void => {
    if (!overview.value) {
        return
    }
    const result = applyRequestProgress(overview.value, progress)
    overview.value = result.overview
    if (result.refetch) {
        scheduleFetch()
    }
}

onMounted(async () => {
    await fetchOverview()
    interval = setInterval(fetchOverview, REFETCH_INTERVAL_MS)
    hubConnection.value = await signalR.connect(
        'TranslationRequests',
        '/signalr/TranslationRequests'
    )
    await hubConnection.value.joinGroup({ group: 'TranslationRequests' })
    hubConnection.value.on('RequestProgress', onRequestProgress)
    hubConnection.value.on('ActiveTranslations', scheduleFetch)
    hubConnection.value.onReconnected(fetchOverview)
})

onUnmounted(() => {
    if (interval) {
        clearInterval(interval)
    }
    hubConnection.value?.off('RequestProgress', onRequestProgress)
    hubConnection.value?.off('ActiveTranslations', scheduleFetch)
    hubConnection.value?.offReconnected(fetchOverview)
})
</script>
