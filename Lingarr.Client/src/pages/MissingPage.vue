<template>
    <div class="w-full">
        <div class="flex flex-wrap items-center justify-between gap-2 bg-tertiary p-4">
            <div class="flex flex-col">
                <span class="font-bold">Missing subtitles</span>
                <span class="text-primary-content/50 text-xs">
                    Media with a source language subtitle and no target language subtitle
                </span>
            </div>
            <div class="flex flex-wrap items-center gap-2">
                <span v-if="result.scannedAt" class="text-primary-content/50 text-xs">
                    Scanned {{ new Date(result.scannedAt).toLocaleTimeString() }}
                </span>
                <ContextMenu v-if="selectedKeys.length > 0" @select="handleTranslateSelected">
                    <ButtonComponent size="sm" variant="accent">
                        Translate selected ({{ selectedKeys.length }})
                    </ButtonComponent>
                </ContextMenu>
                <ButtonComponent size="sm" variant="accent" :loading="loading" @click="fetch(true)">
                    Rescan
                </ButtonComponent>
            </div>
        </div>

        <div v-if="result.truncated" class="px-4 pt-3 text-sm text-accent-content">
            The scan stopped at {{ result.totalCount }} items. Translate some of them and rescan to
            see the rest.
        </div>

        <div class="w-full px-4">
            <div class="border-accent hidden border-b font-bold md:grid md:grid-cols-12">
                <div class="col-span-1 flex items-center justify-center px-4 py-2">
                    <CheckboxComponent
                        :model-value="allSelected"
                        @change="toggleSelectAll()" />
                </div>
                <div class="col-span-6 px-4 py-2">Title</div>
                <div class="col-span-3 px-4 py-2">Missing</div>
                <div class="col-span-2 px-4 py-2" />
            </div>
            <div
                v-for="item in result.items"
                :key="rowKey(item)"
                class="border-accent hover:bg-accent/5 flex flex-wrap items-center gap-x-3 gap-y-2 border-b py-3 transition-colors md:grid md:grid-cols-12 md:gap-0 md:py-0">
                <div class="flex items-center justify-center md:col-span-1 md:px-4 md:py-2">
                    <CheckboxComponent
                        :model-value="selectedKeys.includes(rowKey(item))"
                        @change="toggleSelect(item)" />
                </div>
                <div class="flex items-center gap-2 md:col-span-6 md:px-4 md:py-2">
                    <span>{{ item.title }}</span>
                    <ActiveTranslationBadge
                        :media-id="item.mediaId"
                        :media-type="item.mediaType" />
                </div>
                <div class="flex flex-wrap items-center gap-1 md:col-span-3 md:px-4 md:py-2">
                    <BadgeComponent>{{ item.sourceLanguage.toUpperCase() }}</BadgeComponent>
                    <span>&rarr;</span>
                    <BadgeComponent v-for="language in item.missingLanguages" :key="language">
                        {{ language.toUpperCase() }}
                    </BadgeComponent>
                </div>
                <div class="ml-auto flex items-center md:col-span-2 md:px-4 md:py-2">
                    <ButtonComponent size="xs" variant="accent" @click="translateRows([item])">
                        Translate
                    </ButtonComponent>
                </div>
            </div>
            <div
                v-if="!loading && result.items.length === 0"
                class="py-8 text-center text-primary-content/50">
                Nothing is missing.
            </div>
        </div>

        <PaginationComponent
            v-if="result.totalCount"
            v-model="filter"
            :total-count="result.totalCount"
            :page-size="result.pageSize" />
    </div>
</template>

<script setup lang="ts">
import { computed, onMounted, ref, Ref } from 'vue'
import services from '@/services'
import {
    IFilter,
    ILanguage,
    IMissingSubtitleItem,
    IMissingSubtitleResult,
    MediaType,
    NOTIFICATION_TYPE
} from '@/ts'
import { useNotificationStore } from '@/store/notification'
import { useTranslateStore } from '@/store/translate'
import PaginationComponent from '@/components/common/PaginationComponent.vue'
import CheckboxComponent from '@/components/common/CheckboxComponent.vue'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import BadgeComponent from '@/components/common/BadgeComponent.vue'
import ActiveTranslationBadge from '@/components/common/ActiveTranslationBadge.vue'
import ContextMenu from '@/components/layout/ContextMenu.vue'

const PAGE_SIZE = 50

const translateStore = useTranslateStore()
const notificationStore = useNotificationStore()

const loading = ref(false)
const selected: Ref<Map<string, IMissingSubtitleItem>> = ref(new Map())
const result: Ref<IMissingSubtitleResult> = ref({
    items: [],
    totalCount: 0,
    pageNumber: 1,
    pageSize: PAGE_SIZE,
    truncated: false,
    scannedAt: ''
})

const filter = computed<IFilter>({
    get: () => ({
        pageNumber: result.value.pageNumber,
        searchQuery: '',
        sortBy: '',
        isAscending: true
    }),
    set: (value: IFilter) => {
        void fetch(false, value.pageNumber)
    }
})

const rowKey = (item: IMissingSubtitleItem) => `${item.mediaType}-${item.mediaId}`
const selectedKeys = computed(() => [...selected.value.keys()])
const allSelected = computed(
    () =>
        result.value.items.length > 0 &&
        result.value.items.every((item) => selected.value.has(rowKey(item)))
)

const toggleSelect = (item: IMissingSubtitleItem) => {
    const key = rowKey(item)
    if (selected.value.has(key)) {
        selected.value.delete(key)
    } else {
        selected.value.set(key, item)
    }
}

const toggleSelectAll = () => {
    if (allSelected.value) {
        result.value.items.forEach((item) => selected.value.delete(rowKey(item)))
    } else {
        result.value.items.forEach((item) => selected.value.set(rowKey(item), item))
    }
}

const fetch = async (rescan: boolean, pageNumber: number = 1) => {
    loading.value = true
    try {
        result.value = await services.media.missing(pageNumber, PAGE_SIZE, rescan)
        if (rescan) {
            selected.value.clear()
        }
    } catch (error) {
        console.error('Failed to load missing subtitles:', error)
        notificationStore.notify(NOTIFICATION_TYPE.ERROR, 'Scan failed')
    } finally {
        loading.value = false
    }
}

const translateGroups = async (groups: Map<string, { type: MediaType; ids: number[] }>) => {
    for (const [key, group] of groups) {
        const language = key.split('|')[1]
        await translateStore.bulkTranslate(group.ids, language, group.type)
    }
    notificationStore.notify(NOTIFICATION_TYPE.SUCCESS, 'Translation requests created')
}

const translateRows = async (rows: IMissingSubtitleItem[]) => {
    const groups = new Map<string, { type: MediaType; ids: number[] }>()
    for (const row of rows) {
        for (const language of row.missingLanguages) {
            const key = `${row.mediaType}|${language}`
            const group = groups.get(key) ?? { type: row.mediaType, ids: [] }
            group.ids.push(row.mediaId)
            groups.set(key, group)
        }
    }
    await translateGroups(groups)
}

const handleTranslateSelected = async (language: ILanguage) => {
    const groups = new Map<string, { type: MediaType; ids: number[] }>()
    for (const row of selected.value.values()) {
        const key = `${row.mediaType}|${language.code}`
        const group = groups.get(key) ?? { type: row.mediaType, ids: [] }
        group.ids.push(row.mediaId)
        groups.set(key, group)
    }
    await translateGroups(groups)
    selected.value.clear()
}

onMounted(() => fetch(false))
</script>
