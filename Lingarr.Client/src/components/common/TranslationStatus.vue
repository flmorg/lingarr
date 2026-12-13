<template>
    <span :title="translationStatus.toString()">
        {{ displayStatus }}
    </span>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import {
    TranslationJobType,
    TranslationStatus,
    TRANSLATION_JOB_TYPE,
    TRANSLATION_STATUS
} from '@/ts'

const props = defineProps<{
    translationStatus: TranslationStatus
    jobType?: TranslationJobType | null
}>()

const displayStatus = computed(() => {
    switch (props.translationStatus) {
        case TRANSLATION_STATUS.INPROGRESS:
            if (props.jobType === TRANSLATION_JOB_TYPE.PROOFREAD) {
                return 'Proofreading'
            }
            if (props.jobType === TRANSLATION_JOB_TYPE.TRANSLATION) {
                return 'Translating'
            }
            return 'In Progress'
        default:
            return props.translationStatus
    }
})
</script>
