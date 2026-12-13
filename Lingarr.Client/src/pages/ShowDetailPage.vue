<template>
    <div class="w-full">
        <div class="flex items-center bg-tertiary p-4">
            <ButtonComponent variant="ghost" size="xs" @click="router.push({ name: 'shows' })">
                <ArrowLeft class="ml-1 h-3.5 w-3.5" />
            </ButtonComponent>
        </div>

        <div v-if="loading" class="flex justify-center py-12">
            <LoaderCircleIcon class="text-primary-content/50 h-8 w-8 animate-spin" />
        </div>
        <EmptyState v-else-if="!show">Show not found.</EmptyState>

        <div v-else class="grid grid-cols-1 gap-4 p-4">
            <CardComponent :title="show.title">
                <template #content>
                    <div class="flex flex-wrap gap-6">
                        <PosterThumb
                            :images="show.images"
                            route="show"
                            :title="show.title"
                            size-classes="h-60 w-40" />
                        <div class="flex flex-col gap-4">
                            <div class="flex items-center gap-2">
                                <ToggleButton
                                    v-model="show.includeInTranslation"
                                    size="small"
                                    @toggle:update="
                                        () =>
                                            showStore.include(
                                                MEDIA_TYPE.SHOW,
                                                show!.id,
                                                show!.includeInTranslation
                                            )
                                    " />
                                <span class="text-sm">Include in translation</span>
                            </div>
                            <div class="flex items-center gap-2">
                                <ThresholdInput
                                    :model-value="show.translationAgeThreshold ?? null"
                                    :save="
                                        async (value) => {
                                            show!.translationAgeThreshold = value
                                            await showStore.updateThreshold(
                                                MEDIA_TYPE.SHOW,
                                                show!.id,
                                                value
                                            )
                                        }
                                    " />
                                <span class="text-sm">Delay</span>
                            </div>
                            <CoverageBadges
                                v-if="coverage"
                                :languages="coverage.languages"
                                :total="coverage.totalEpisodes" />
                        </div>
                    </div>
                </template>
            </CardComponent>

            <CardComponent title="Prompt">
                <template #content>
                    <MediaPromptEditor
                        :media-type="MEDIA_TYPE.SHOW"
                        :id="show.id"
                        :initial-glossary="show.glossary"
                        :initial-prompt-override="show.promptOverride" />
                </template>
            </CardComponent>

            <SeasonTable :seasons="show.seasons" :coverage="coverage?.seasons" />
        </div>
    </div>
</template>

<script setup lang="ts">
import { onMounted, ref, Ref } from 'vue'
import { useRouter } from 'vue-router'
import EmptyState from '@/components/common/EmptyState.vue'
import services from '@/services'
import { IShow, IShowCoverage, MEDIA_TYPE } from '@/ts'
import { useInstanceStore } from '@/store/instance'
import { useShowStore } from '@/store/show'
import ArrowLeft from '@/components/icons/ArrowLeft.vue'
import LoaderCircleIcon from '@/components/icons/LoaderCircleIcon.vue'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import CardComponent from '@/components/common/CardComponent.vue'
import PosterThumb from '@/components/common/PosterThumb.vue'
import ThresholdInput from '@/components/common/ThresholdInput.vue'
import ToggleButton from '@/components/common/ToggleButton.vue'
import CoverageBadges from '@/components/features/show/CoverageBadges.vue'
import MediaPromptEditor from '@/components/features/show/MediaPromptEditor.vue'
import SeasonTable from '@/components/features/show/SeasonTable.vue'

const props = defineProps<{
    id: string
}>()

const router = useRouter()
const showStore = useShowStore()
const instanceStore = useInstanceStore()
const loading = ref(true)
const show: Ref<IShow | null> = ref(null)
const coverage: Ref<IShowCoverage | null> = ref(null)

onMounted(async () => {
    try {
        show.value = await services.media.show(Number(props.id))
        instanceStore.setPoster({ content: show.value, type: 'show' })
    } catch {
        show.value = null
    } finally {
        loading.value = false
    }
    if (show.value) {
        try {
            const [entry] = await services.media.coverage([show.value.id])
            coverage.value = entry ?? null
        } catch (error) {
            console.error('Failed to load subtitle coverage:', error)
        }
    }
})
</script>
