<template>
    <div class="flex flex-wrap items-center gap-2">
        <button
            v-for="option in chips"
            :key="option.value"
            type="button"
            class="cursor-pointer rounded-md border border-accent px-2 py-0.5 text-xs transition-colors"
            :class="
                isActive(option.value)
                    ? 'bg-accent text-accent-content'
                    : 'text-primary-content hover:bg-accent/20'
            "
            @click="toggle(option.value)">
            {{ option.label }}
        </button>
    </div>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { IOptions } from '@/ts'

const emit = defineEmits<{ 'update:modelValue': [value: string[]] }>()
const props = defineProps<{
    modelValue: string[]
    options: IOptions[]
}>()

const ALL = ''

const chips = computed<IOptions[]>(() => [{ label: 'All', value: ALL }, ...props.options])

const isActive = (value: string) =>
    value === ALL ? props.modelValue.length === 0 : props.modelValue.includes(value)

const toggle = (value: string) => {
    if (value === ALL) {
        emit('update:modelValue', [])
        return
    }
    emit(
        'update:modelValue',
        props.modelValue.includes(value)
            ? props.modelValue.filter((status) => status !== value)
            : [...props.modelValue, value]
    )
}
</script>
