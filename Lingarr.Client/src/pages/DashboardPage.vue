<template>
    <div class="space-y-4 p-4">
        <DashboardOverview />
        <StatisticsComponent />
    </div>
</template>

<script setup lang="ts">
import DashboardOverview from '@/components/features/dashboard/DashboardOverview.vue'
import StatisticsComponent from '@/components/features/dashboard/StatisticsComponent.vue'
</script>
