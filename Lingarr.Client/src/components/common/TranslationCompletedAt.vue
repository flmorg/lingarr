<template>
    <span :title="formatDateTime(completedAt)">
        {{ formatRelativeTime(completedAt) }}
    </span>
</template>

<script setup lang="ts">
import { formatDateTime, formatRelativeTime } from '@/utils/date'

defineProps<{
    completedAt: string
}>()
</script>
