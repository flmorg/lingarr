<template>
    <div v-if="languages.length" class="flex flex-wrap items-center gap-1">
        <BadgeComponent
            v-for="entry in languages"
            :key="entry.language"
            :classes="badgeClasses(entry)"
            :title="`${entry.covered} of ${total} episodes have a ${entry.language.toUpperCase()} subtitle`">
            {{ entry.language.toUpperCase() }} {{ entry.covered }}/{{ total }}
        </BadgeComponent>
    </div>
</template>

<script setup lang="ts">
import { ILanguageCoverage } from '@/ts'
import BadgeComponent from '@/components/common/BadgeComponent.vue'

const props = withDefaults(
    defineProps<{
        languages?: ILanguageCoverage[]
        total: number
    }>(),
    { languages: () => [] }
)

const badgeClasses = (entry: ILanguageCoverage) =>
    props.total > 0 && entry.covered >= props.total
        ? 'text-white border-green-200 bg-green-500/50'
        : 'text-primary-content border-accent bg-secondary'
</script>
