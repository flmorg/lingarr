<template>
    <div class="flex flex-col gap-4">
        <TextAreaComponent
            v-model="glossary"
            label="Glossary"
            :rows="6"
            placeholder="oppa = oppa&#10;Kim Tae-yang = Kim Tae-yang" />
        <p class="text-primary-content/50 text-xs">
            One entry per line as "source = target". The entries are added to the system prompt, or
            replace {glossary} when the prompt contains it.
        </p>
        <TextAreaComponent
            v-model="promptOverride"
            label="Prompt override"
            :rows="6"
            placeholder="Leave empty to use the configured system prompt" />
        <p class="text-primary-content/50 text-xs">
            Replaces the configured system prompt for this title. Placeholders such as
            {sourceLanguage} and {targetLanguage} still apply.
        </p>
        <div>
            <ButtonComponent size="sm" variant="accent" :loading="saving" @click="save">
                Save
            </ButtonComponent>
        </div>
    </div>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import services from '@/services'
import { MediaType } from '@/ts'
import { useNotificationStore } from '@/store/notification'
import ButtonComponent from '@/components/common/ButtonComponent.vue'
import TextAreaComponent from '@/components/common/TextAreaComponent.vue'

const props = defineProps<{
    mediaType: MediaType
    id: number
    initialGlossary?: string | null
    initialPromptOverride?: string | null
}>()

const emit = defineEmits<{
    (e: 'saved', value: { glossary: string; promptOverride: string }): void
}>()

const notificationStore = useNotificationStore()
const glossary = ref(props.initialGlossary ?? '')
const promptOverride = ref(props.initialPromptOverride ?? '')
const saving = ref(false)

const save = async () => {
    saving.value = true
    try {
        await notificationStore.trackSave(() =>
            services.media.setPrompt({
                mediaType: props.mediaType,
                id: props.id,
                glossary: glossary.value,
                promptOverride: promptOverride.value
            })
        )
        emit('saved', { glossary: glossary.value, promptOverride: promptOverride.value })
    } catch {
        return
    } finally {
        saving.value = false
    }
}
</script>
