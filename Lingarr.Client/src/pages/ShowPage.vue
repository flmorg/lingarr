<template>
    <div v-if="settingsCompleted === 'true'" class="w-full">
        <div class="flex flex-wrap items-center justify-between gap-2 bg-tertiary p-4">
            <SearchComponent v-model="filter" />
            <div
                class="flex w-full flex-col gap-2 lg:w-fit lg:flex-row lg:flex-wrap lg:items-center lg:justify-between">
                <ToggleButton
                    v-model="navigateToDetails"
                    size="small"
                    label="Open details on request" />
                <ContextMenu
                    v-if="isSelectMode && showStore.selectedShows.length > 0"
                    @select="handleTranslate">
                    <ButtonComponent size="sm" variant="accent">
                        Translate ({{ showStore.selectedShows.length }})
                    </ButtonComponent>
                </ContextMenu>
                <ButtonComponent size="sm" variant="accent" @click="toggleSelectMode">
                    {{ isSelectMode ? 'Cancel' : 'Translate multiple' }}
                </ButtonComponent>
                <ButtonComponent
                    size="sm"
                    variant="accent"
                    @click="showStore.includeAll(MEDIA_TYPE.SHOW, true)">
                    Include All
                </ButtonComponent>
                <ButtonComponent
                    size="sm"
                    variant="accent"
                    @click="showStore.includeAll(MEDIA_TYPE.SHOW, false)">
                    Exclude All
                </ButtonComponent>
                <span class="text-sm text-accent-content">
                    {{ showStore.includeSummary.included }}/{{ showStore.includeSummary.total }}
                    included
                </span>
                <div class="flex flex-wrap items-center gap-2">
                    <SortControls
                        v-model="filter"
                        :options="[
                            {
                                label: 'Sort by Title',
                                value: 'Title'
                            },
                            {
                                label: 'Sort by Added',
                                value: 'DateAdded'
                            }
                        ]" />
                    <ReloadComponent @toggle:update="showStore.fetch()" />
                </div>
            </div>
        </div>

        <div class="w-full px-4">
            <!-- Shows -->
            <div class="table-head hidden md:grid md:grid-cols-12">
                <div :class="isSelectMode ? 'col-span-7' : 'col-span-8'" class="px-4 py-2">
                    Title
                </div>
                <div class="col-span-1 px-4 py-2">Include</div>
                <div class="col-span-3 px-4 py-2">Delay</div>
                <div
                    v-if="isSelectMode"
                    class="col-span-1 flex items-center justify-center px-4 py-2">
                    <CheckboxComponent
                        :model-value="showStore.selectAll"
                        @change="showStore.toggleSelectAll()" />
                </div>
            </div>
            <div v-for="item in shows.items" :key="item.id">
                <div
                    class="data-row hover-row flex cursor-pointer flex-wrap items-center gap-x-3 gap-y-2 py-3 md:grid md:grid-cols-12 md:gap-0 md:py-0"
                    @click="toggleShow(item)">
                    <div
                        :class="isSelectMode ? 'md:col-span-7' : 'md:col-span-8'"
                        class="flex w-full items-center gap-2 md:w-auto md:px-4 md:py-2">
                        <CaretButton :is-expanded="expandedShow !== item.id" class="pr-2" />
                        <PosterThumb :images="item.images" route="show" :title="item.title" />
                        <router-link
                            :to="{ name: 'show-detail', params: { id: item.id } }"
                            class="hover:underline"
                            @click.stop>
                            {{ item.title }}
                        </router-link>
                        <ActiveTranslationBadge :show="item" />
                        <CoverageBadges
                            v-if="showStore.coverage[item.id]"
                            :languages="showStore.coverage[item.id].languages"
                            :total="showStore.coverage[item.id].totalEpisodes" />
                        <span v-if="isSelectMode" class="ml-auto md:hidden" @click.stop>
                            <CheckboxComponent
                                :model-value="showStore.selectedShows.some((s) => s.id === item.id)"
                                @change="showStore.toggleSelect(item)" />
                        </span>
                    </div>
                    <div class="flex items-center gap-2 md:col-span-1 md:px-4 md:py-2" @click.stop>
                        <ToggleButton
                            v-model="item.includeInTranslation"
                            size="small"
                            @toggle:update="
                                () =>
                                    showStore.include(
                                        MEDIA_TYPE.SHOW,
                                        item.id,
                                        item.includeInTranslation
                                    )
                            " />
                        <span
                            class="text-primary-content/50 text-xs font-semibold tracking-wide uppercase md:hidden">
                            Include
                        </span>
                    </div>
                    <div class="flex items-center gap-2 md:col-span-3 md:px-4 md:py-2" @click.stop>
                        <ThresholdInput
                            :model-value="item.translationAgeThreshold ?? null"
                            :save="
                                async (value) => {
                                    item.translationAgeThreshold = value
                                    await showStore.updateThreshold(MEDIA_TYPE.SHOW, item.id, value)
                                }
                            " />
                        <span
                            class="text-primary-content/50 text-xs font-semibold tracking-wide uppercase md:hidden">
                            Delay
                        </span>
                    </div>
                    <div
                        v-if="isSelectMode"
                        class="hidden items-center justify-center px-4 py-2 md:col-span-1 md:flex"
                        @click.stop>
                        <CheckboxComponent
                            :model-value="showStore.selectedShows.some((s) => s.id === item.id)"
                            @change="showStore.toggleSelect(item)" />
                    </div>
                </div>
                <SeasonTable
                    v-if="expandedShow === item.id"
                    :seasons="item.seasons"
                    :coverage="showStore.coverage[item.id]?.seasons" />
            </div>
            <EmptyState v-if="!shows.items.length">No shows match the current filters.</EmptyState>
        </div>

        <PaginationComponent
            v-if="shows.totalCount"
            v-model="filter"
            :total-count="shows.totalCount"
            :page-size="shows.pageSize" />
    </div>
    <NoMediaNotification v-else />
</template>

<script setup lang="ts">
import { ref, Ref, computed, onMounted, ComputedRef, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { IFilter, ILanguage, IPagedResult, IShow, MEDIA_TYPE, SETTINGS } from '@/ts'
import useDebounce from '@/composables/useDebounce'
import { useInstanceStore } from '@/store/instance'
import { useSettingStore } from '@/store/setting'
import { useShowStore } from '@/store/show'
import { useTranslateStore } from '@/store/translate'
import EmptyState from '@/components/common/EmptyState.vue'
import PaginationComponent from '@/components/common/PaginationComponent.vue'
import SearchComponent from '@/components/common/SearchComponent.vue'
import CaretButton from '@/components/common/CaretButton.vue'
import SortControls from '@/components/common/SortControls.vue'
import ReloadComponent from '@/components/common/ReloadComponent.vue'
import NoMediaNotification from '@/components/common/NoMediaNotification.vue'
import ToggleButton from '@/components/common/ToggleButton.vue'
import SeasonTable from '@/components/features/show/SeasonTable.vue'
import ThresholdInput from '@/components/common/ThresholdInput.vue'
import CheckboxComponent from '@/components/common/CheckboxComponent.vue'
import ContextMenu from '@/components/layout/ContextMenu.vue'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import ActiveTranslationBadge from '@/components/common/ActiveTranslationBadge.vue'
import CoverageBadges from '@/components/features/show/CoverageBadges.vue'
import PosterThumb from '@/components/common/PosterThumb.vue'

const route = useRoute()
const router = useRouter()
const instanceStore = useInstanceStore()
const showStore = useShowStore()
const settingStore = useSettingStore()
const translateStore = useTranslateStore()
const expandedShow: Ref<boolean | number | null> = ref(null)

const settingsCompleted: ComputedRef<string> = computed(
    () => settingStore.getSetting(SETTINGS.SONARR_SETTINGS_COMPLETED) as string
)

const navigateToDetails = computed({
    get: () => settingStore.getSetting(SETTINGS.NAVIGATE_TO_DETAILS_ON_REQUEST) as string,
    set: (value: string) => {
        settingStore.updateSetting(SETTINGS.NAVIGATE_TO_DETAILS_ON_REQUEST, value, true)
    }
})

const shows: ComputedRef<IPagedResult<IShow>> = computed(() => showStore.get)
const filter: ComputedRef<IFilter> = computed({
    get: () => showStore.getFilter,
    set: useDebounce((value: IFilter) => {
        showStore.setFilter(value)
    }, 300)
})

const toggleShow = async (show: IShow) => {
    if (expandedShow.value === show.id) {
        expandedShow.value = null
        return
    }
    instanceStore.setPoster({ content: show, type: 'show' })
    expandedShow.value = show.id
}

const isSelectMode = ref(false)

const toggleSelectMode = () => {
    isSelectMode.value = !isSelectMode.value
    if (!isSelectMode.value) {
        showStore.clearSelection()
    }
}

const handleTranslate = async (language: ILanguage) => {
    await translateStore.bulkTranslate(
        showStore.selectedShows.map((s) => s.id),
        language.code,
        MEDIA_TYPE.SHOW
    )
    showStore.clearSelection()
    isSelectMode.value = false
}

const DEFAULT_FILTER: IFilter = {
    searchQuery: '',
    sortBy: 'Title',
    isAscending: true,
    pageNumber: 1
}

const filterFromQuery = (): IFilter => {
    const page = Number(route.query.page)
    return {
        searchQuery:
            typeof route.query.q === 'string' ? route.query.q : DEFAULT_FILTER.searchQuery,
        sortBy: typeof route.query.sort === 'string' ? route.query.sort : DEFAULT_FILTER.sortBy,
        isAscending:
            route.query.asc === undefined
                ? DEFAULT_FILTER.isAscending
                : route.query.asc === 'true',
        pageNumber: Number.isInteger(page) && page > 0 ? page : DEFAULT_FILTER.pageNumber
    }
}

const queryFromFilter = (value: IFilter) => {
    const query: Record<string, string> = {}
    if (value.searchQuery !== DEFAULT_FILTER.searchQuery) {
        query.q = value.searchQuery
    }
    if (value.sortBy !== DEFAULT_FILTER.sortBy) {
        query.sort = value.sortBy
    }
    if (value.isAscending !== DEFAULT_FILTER.isAscending) {
        query.asc = String(value.isAscending)
    }
    if (value.pageNumber !== DEFAULT_FILTER.pageNumber) {
        query.page = String(value.pageNumber)
    }
    return query
}

watch(
    () => showStore.filter,
    (value) => {
        router.replace({ query: queryFromFilter(value) })
    },
    { deep: true }
)

onMounted(async () => {
    showStore.filter = filterFromQuery()
    await showStore.fetch()
})
</script>
