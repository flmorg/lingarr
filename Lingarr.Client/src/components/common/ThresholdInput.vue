<template>
    <div class="flex items-center gap-1">
        <InputComponent
            :model-value="modelValue"
            placeholder="hours"
            class="w-14"
            size="sm"
            :validation-type="INPUT_VALIDATION_TYPE.NUMBER"
            :type="INPUT_TYPE.NUMBER"
            @update:value="handleUpdate" />
        <span class="text-primary-content/50 text-xs">h</span>
        <span role="status" class="flex h-4 w-4 items-center">
            <CheckMarkIcon
                v-if="status === THRESHOLD_STATUS.SAVED"
                class="h-4 w-4 text-green-500"
                aria-label="Saved" />
            <TimesCircleIcon
                v-else-if="status === THRESHOLD_STATUS.ERROR"
                class="h-4 w-4 text-red-500"
                aria-label="Save failed" />
        </span>
    </div>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { INPUT_TYPE, INPUT_VALIDATION_TYPE } from '@/ts'
import InputComponent from '@/components/common/InputComponent.vue'
import CheckMarkIcon from '@/components/icons/CheckMarkIcon.vue'
import TimesCircleIcon from '@/components/icons/TimesCircleIcon.vue'

const THRESHOLD_STATUS = {
    IDLE: 'idle',
    SAVED: 'saved',
    ERROR: 'error'
} as const

type ThresholdStatus = (typeof THRESHOLD_STATUS)[keyof typeof THRESHOLD_STATUS]

const { save } = defineProps<{
    modelValue: string | null
    save: (value: string) => Promise<void>
}>()

const status = ref<ThresholdStatus>(THRESHOLD_STATUS.IDLE)
let resetTimer: ReturnType<typeof setTimeout> | undefined

const handleUpdate = async (value: string) => {
    clearTimeout(resetTimer)
    try {
        await save(value)
        status.value = THRESHOLD_STATUS.SAVED
    } catch {
        status.value = THRESHOLD_STATUS.ERROR
    }
    resetTimer = setTimeout(() => {
        status.value = THRESHOLD_STATUS.IDLE
    }, 1500)
}
</script>
