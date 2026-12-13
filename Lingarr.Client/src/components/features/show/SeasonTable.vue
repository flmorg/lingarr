<template>
    <div class="bg-secondary p-4">
        <div class="mb-2 flex flex-wrap items-center justify-end gap-2">
            <ContextMenu v-if="selectMode && selectedIds.length > 0" @select="handleTranslate">
                <ButtonComponent size="xs" variant="accent">
                    Translate selected ({{ selectedIds.length }})
                </ButtonComponent>
            </ContextMenu>
            <ButtonComponent size="xs" variant="accent" @click="toggleSelectMode">
                {{ selectMode ? 'Cancel' : 'Select episodes' }}
            </ButtonComponent>
        </div>
        <div
            class="grid grid-cols-12 border-b-2 border-secondary bg-primary font-bold text-secondary-content">
            <div class="col-span-6 px-4 py-2 md:col-span-3">Season</div>
            <div class="col-span-6 flex justify-between px-4 py-2 md:col-span-8">
                <span>Episodes</span>
                <span class="hidden md:block">Include</span>
                <span class="block md:hidden">✓</span>
            </div>
        </div>
        <!-- Seasons -->
        <div
            v-for="season in seasons"
            :key="season.id"
            class="bg-primary text-sm text-accent-content md:text-base">
            <div
                class="grid grid-cols-12 transition-colors"
                :class="{ 'cursor-pointer hover:bg-accent/5': season.episodes.length }"
                @click="toggleSeason(season)">
                <div class="col-span-6 flex select-none items-center px-4 py-2 md:col-span-3">
                    <CaretButton
                        v-if="season.episodes.length"
                        :is-expanded="expandedSeason?.id !== season.id"
                        class="pr-2" />
                    <div v-else class="w-7" />
                    <span v-if="selectMode" class="pr-2" @click.stop>
                        <CheckboxComponent
                            :model-value="isSeasonSelected(season)"
                            @change="toggleSeasonSelection(season)" />
                    </span>
                    <span v-if="season.seasonNumber == 0">Specials</span>
                    <span v-else>Season {{ season.seasonNumber }}</span>
                </div>
                <div class="col-span-6 flex select-none justify-between px-4 py-2 md:col-span-8">
                    <div class="flex flex-wrap items-center gap-2">
                        <span>
                            {{ season.episodes.length }}
                            episodes
                        </span>
                        <CoverageBadges
                            v-if="getCoverage(season.id)"
                            :languages="getCoverage(season.id)?.languages"
                            :total="getCoverage(season.id)?.totalEpisodes ?? 0" />
                    </div>
                    <span @click.stop>
                        <ToggleButton
                            v-model="season.includeInTranslation"
                            size="small"
                            @toggle:update="
                                () =>
                                    showStore.include(
                                        MEDIA_TYPE.SEASON,
                                        season.id,
                                        season.includeInTranslation
                                    )
                            " />
                    </span>
                </div>
            </div>
            <EpisodeTable
                v-if="expandedSeason?.id === season.id"
                :subtitles="subtitles"
                :episodes="season.episodes"
                :selectable="selectMode"
                :selected-ids="selectedIds"
                @toggle="toggleEpisode" />
        </div>
    </div>
</template>

<script setup lang="ts">
import { ref, Ref } from 'vue'
import { ILanguage, ISeason, ISeasonCoverage, ISubtitle, MEDIA_TYPE } from '@/ts'
import EpisodeTable from '@/components/features/show/EpisodeTable.vue'
import CoverageBadges from '@/components/features/show/CoverageBadges.vue'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import CheckboxComponent from '@/components/common/CheckboxComponent.vue'
import ContextMenu from '@/components/layout/ContextMenu.vue'
import CaretButton from '@/components/common/CaretButton.vue'
import ToggleButton from '@/components/common/ToggleButton.vue'
import services from '@/services'
import { useShowStore } from '@/store/show'
import { useTranslateStore } from '@/store/translate'

const props = defineProps<{
    seasons: ISeason[]
    coverage?: ISeasonCoverage[]
}>()

const getCoverage = (seasonId: number) =>
    props.coverage?.find((entry) => entry.seasonId === seasonId)

const showStore = useShowStore()
const translateStore = useTranslateStore()
const subtitles: Ref<ISubtitle[]> = ref([])
const expandedSeason: Ref<ISeason | null> = ref(null)

const selectMode = ref(false)
const selectedIds: Ref<number[]> = ref([])

const toggleSelectMode = () => {
    selectMode.value = !selectMode.value
    selectedIds.value = []
}

const toggleEpisode = (id: number) => {
    selectedIds.value = selectedIds.value.includes(id)
        ? selectedIds.value.filter((selectedId) => selectedId !== id)
        : [...selectedIds.value, id]
}

const isSeasonSelected = (season: ISeason) =>
    season.episodes.length > 0 &&
    season.episodes.every((episode) => selectedIds.value.includes(episode.id))

const toggleSeasonSelection = (season: ISeason) => {
    const ids = season.episodes.map((episode) => episode.id)
    selectedIds.value = isSeasonSelected(season)
        ? selectedIds.value.filter((id) => !ids.includes(id))
        : [...new Set([...selectedIds.value, ...ids])]
}

const handleTranslate = async (language: ILanguage) => {
    await translateStore.bulkTranslate(selectedIds.value, language.code, MEDIA_TYPE.EPISODE)
    selectedIds.value = []
    selectMode.value = false
}

async function toggleSeason(season: ISeason) {
    if (!season.episodes.length) return
    if (expandedSeason.value?.id === season.id) {
        expandedSeason.value = null
        return
    }
    expandedSeason.value = season
    await collectSubtitles()
}

async function collectSubtitles() {
    if (expandedSeason.value?.path) {
        subtitles.value = await services.subtitle.getSeasonSubtitles(expandedSeason.value.id)
    }
}
</script>
