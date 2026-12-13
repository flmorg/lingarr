<template>
    <div v-if="message" class="rounded-md border p-4" :class="[borderClass, bgClass]">
        <div class="flex items-start">
            <div v-if="showIcon" class="shrink-0">
                <CheckMarkCircleIcon v-if="type === 'success'" class="h-5 w-5" :class="iconClass" />
                <TimesCircleIcon v-else-if="type === 'error'" class="h-5 w-5" :class="iconClass" />
                <ExclamationIcon v-else class="h-5 w-5" :class="iconClass" />
            </div>
            <div :class="{ 'ml-3': showIcon }">
                <p class="text-sm" :class="textClass">{{ message }}</p>
            </div>
        </div>
    </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import CheckMarkCircleIcon from '@/components/icons/CheckMarkCircleIcon.vue'
import TimesCircleIcon from '@/components/icons/TimesCircleIcon.vue'
import ExclamationIcon from '@/components/icons/ExclamationIcon.vue'

type MessageType = 'success' | 'error' | 'warning' | 'info'

const props = withDefaults(
    defineProps<{
        message?: string
        type?: MessageType
        showIcon?: boolean
    }>(),
    {
        type: 'info',
        showIcon: false
    }
)

const borderClass = computed(() => {
    switch (props.type) {
        case 'success':
            return 'border-success/50'
        case 'error':
            return 'border-danger/50'
        case 'warning':
            return 'border-warning/50'
        case 'info':
            return 'border-info/50'
        default:
            return 'border-accent/40/50'
    }
})

const bgClass = computed(() => {
    switch (props.type) {
        case 'success':
            return 'bg-success/20'
        case 'error':
            return 'bg-danger/20'
        case 'warning':
            return 'bg-warning/20'
        case 'info':
            return 'bg-info/20'
        default:
            return 'bg-tertiary/20'
    }
})

const textClass = computed(() => {
    switch (props.type) {
        case 'success':
            return 'text-success'
        case 'error':
            return 'text-danger'
        case 'warning':
            return 'text-warning'
        case 'info':
            return 'text-info'
        default:
            return 'text-primary-content/70'
    }
})

const iconClass = computed(() => {
    switch (props.type) {
        case 'success':
            return 'text-success'
        case 'error':
            return 'text-danger'
        case 'warning':
            return 'text-warning'
        case 'info':
            return 'text-info'
        default:
            return 'text-primary-content/70'
    }
})
</script>
