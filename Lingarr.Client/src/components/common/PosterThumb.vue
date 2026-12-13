<template>
    <div
        class="flex shrink-0 items-center justify-center overflow-hidden rounded-sm border border-accent/40 bg-secondary"
        :class="sizeClasses || 'h-12 w-8'">
        <img
            v-if="source"
            :src="source"
            :alt="`${title} poster`"
            loading="lazy"
            decoding="async"
            class="h-full w-full object-cover"
            @error="handleError" />
        <MovieIcon v-else-if="route === 'movie'" class="h-1/2 w-1/2 text-primary-content/40" />
        <ShowIcon v-else class="h-1/2 w-1/2 text-primary-content/40" />
    </div>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { IImage } from '@/ts'
import { resolveUrl } from '@/utils/baseUrl'
import MovieIcon from '@/components/icons/MovieIcon.vue'
import ShowIcon from '@/components/icons/ShowIcon.vue'

const POSTER_TYPE = 'poster'
const SMALL_SUFFIX = '-250'

const props = withDefaults(
    defineProps<{
        images?: IImage[]
        route: 'show' | 'movie'
        title: string
        sizeClasses?: string
    }>(),
    { images: () => [], sizeClasses: '' }
)

const failures = ref(0)

const posterPath = computed(
    () => props.images.find((image) => image.type === POSTER_TYPE)?.path ?? ''
)

const source = computed(() => {
    if (!posterPath.value || failures.value > 1) {
        return ''
    }
    const path =
        failures.value === 0
            ? posterPath.value.replace(/(\.\w+)$/, `${SMALL_SUFFIX}$1`)
            : posterPath.value
    return resolveUrl(`/api/image/${props.route}${path}`)
})

const handleError = () => {
    failures.value++
}
</script>
