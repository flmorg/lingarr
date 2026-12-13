<template>
    <div class="flex items-center gap-2">
        <button
            title="View details"
            aria-label="View details"
            class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
            @click="router.push({ name: 'translation-detail', params: { id: item.id } })">
            <EyeOnIcon class="h-5 w-5" />
        </button>
        <div class="flex min-w-20 items-center gap-2">
            <LoaderCircleIcon v-if="loading" class="h-5 w-5 animate-spin" />
            <template v-else-if="inProgress">
                <button
                    v-if="runnableNext"
                    title="Run next, move to the priority queue"
                    aria-label="Run next"
                    class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                    @click="executeAction(TRANSLATION_ACTIONS.RUN_NEXT)">
                    <ArrowUp class="h-5 w-5" />
                </button>
                <button
                    title="Cancel"
                    aria-label="Cancel"
                    class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                    @click="executeAction(TRANSLATION_ACTIONS.CANCEL)">
                    <TimesIcon class="h-5 w-5" />
                </button>
            </template>
            <template v-else-if="removable">
                <button
                    v-if="resumable"
                    :disabled="loading"
                    title="Resume, reuse already-translated lines"
                    aria-label="Resume"
                    class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                    @click="executeAction(TRANSLATION_ACTIONS.RESUME)">
                    <StartIcon class="h-5 w-5" />
                </button>
                <button
                    v-if="proofreadable"
                    :disabled="loading"
                    title="Proofread, compare against the source and correct mistranslations"
                    aria-label="Proofread"
                    class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                    @click="executeAction(TRANSLATION_ACTIONS.PROOFREAD)">
                    <SearchIcon class="h-5 w-5" />
                </button>
                <button
                    v-if="confirmingRetry"
                    :disabled="loading"
                    title="Discards stored lines and starts over"
                    class="cursor-pointer whitespace-nowrap text-xs font-semibold text-primary-content transition-colors hover:text-primary-content/50"
                    @click="confirmRetry">
                    Start over?
                </button>
                <button
                    v-else
                    :disabled="loading"
                    title="Retry, start over"
                    aria-label="Retry"
                    class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                    @click="requestRetry">
                    <RetryIcon class="h-5 w-5" />
                </button>
                <button
                    :disabled="loading"
                    title="Remove"
                    aria-label="Remove"
                    class="hover:text-primary-content/50 cursor-pointer text-primary-content transition-colors"
                    @click="executeAction(TRANSLATION_ACTIONS.REMOVE)">
                    <TrashIcon class="h-5 w-5" />
                </button>
            </template>
        </div>
    </div>
</template>

<script setup lang="ts">
import { ref, computed, watch, onBeforeUnmount } from 'vue'
import { useRouter } from 'vue-router'
import { ITranslationRequest, TRANSLATION_ACTIONS, TRANSLATION_STATUS } from '@/ts'
import useTranslationRequestStore from '@/store/translationRequest'
import TimesIcon from '@/components/icons/TimesIcon.vue'
import LoaderCircleIcon from '@/components/icons/LoaderCircleIcon.vue'
import TrashIcon from '@/components/icons/TrashIcon.vue'
import RetryIcon from '@/components/icons/RetryIcon.vue'
import StartIcon from '@/components/icons/StartIcon.vue'
import SearchIcon from '@/components/icons/SearchIcon.vue'
import EyeOnIcon from '@/components/icons/EyeOnIcon.vue'
import ArrowUp from '@/components/icons/ArrowUp.vue'
const router = useRouter()
const translationRequestStore = useTranslationRequestStore()

const props = defineProps<{
    item: ITranslationRequest
    onAction: (action: TRANSLATION_ACTIONS) => Promise<void>
}>()

const loading = ref(false)

const inProgress = computed(
    () =>
        props.item.status === TRANSLATION_STATUS.INPROGRESS ||
        props.item.status === TRANSLATION_STATUS.PENDING
)

const runnableNext = computed(
    () => props.item.status === TRANSLATION_STATUS.PENDING && !props.item.isPriority
)

const removable = computed(
    () =>
        props.item.status !== TRANSLATION_STATUS.PENDING &&
        props.item.status !== TRANSLATION_STATUS.INPROGRESS
)

const resumable = computed(
    () =>
        props.item.status === TRANSLATION_STATUS.FAILED ||
        props.item.status === TRANSLATION_STATUS.CANCELLED ||
        props.item.status === TRANSLATION_STATUS.INTERRUPTED
)

const proofreadable = computed(
    () =>
        props.item.status === TRANSLATION_STATUS.COMPLETED &&
        !!props.item.translatedSubtitle &&
        translationRequestStore.proofreadSupported
)

const confirmingRetry = ref(false)
let confirmTimer: ReturnType<typeof setTimeout> | undefined

const clearConfirm = () => {
    clearTimeout(confirmTimer)
    confirmingRetry.value = false
}

const requestRetry = () => {
    confirmingRetry.value = true
    confirmTimer = setTimeout(clearConfirm, 4000)
}

const confirmRetry = () => {
    clearConfirm()
    executeAction(TRANSLATION_ACTIONS.RETRY)
}

onBeforeUnmount(() => clearTimeout(confirmTimer))

const executeAction = async (action: TRANSLATION_ACTIONS) => {
    loading.value = true
    try {
        await props.onAction(action)
    } catch {
        loading.value = false
        return
    }

    if (
        action == TRANSLATION_ACTIONS.RETRY ||
        action == TRANSLATION_ACTIONS.PROOFREAD ||
        action == TRANSLATION_ACTIONS.RUN_NEXT
    ) {
        loading.value = false
    }
}

watch(
    () => props.item.status,
    () => {
        loading.value = false
    }
)
</script>
