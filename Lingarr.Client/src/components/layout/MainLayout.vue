<template>
    <div
        :class="[`${instanceStore.getTheme}`, 'flex min-h-screen bg-primary text-primary-content']">
        <AsideNavigation />

        <div class="flex w-full flex-col drop-shadow-xl">
            <!-- Header -->
            <header class="bg-secondary px-4 py-2 shadow-lg sm:px-6 lg:px-8">
                <div class="flex w-full items-center justify-between space-x-2 md:justify-end">
                    <div class="md:hidden">
                        <MenuIcon class="block h-5 w-5 cursor-pointer" @click="isOpen = !isOpen" />
                    </div>
                    <div class="flex items-center justify-between">
                        <DropdownComponent width="medium">
                            <template #button>
                                <ThemeIcon class="h-5 w-5" />
                            </template>
                            <template #content>
                                <div
                                    class="py-1"
                                    aria-orientation="vertical"
                                    role="menu"
                                    aria-labelledby="options-menu">
                                    <button
                                        v-for="theme in Object.values(THEMES)"
                                        :key="theme"
                                        class="hover:bg-secondary-focus block w-full cursor-pointer px-4 py-2 text-left text-sm capitalize text-secondary-content"
                                        @click="setTheme(theme)">
                                        {{ theme }}
                                    </button>
                                </div>
                            </template>
                        </DropdownComponent>
                    </div>
                </div>
            </header>
            <div
                v-if="isConnectionLost"
                role="status"
                class="bg-yellow-500 px-4 py-1 text-center text-sm font-medium text-black">
                Live updates paused, reconnecting...
            </div>
            <!-- Main Content -->
            <main class="flex-1">
                <router-view v-slot="{ Component }">
                    <transition name="fade" mode="out-in">
                        <component :is="Component" />
                    </transition>
                </router-view>
            </main>
            <div
                class="pointer-events-none fixed bottom-4 right-4 z-50 flex w-full max-w-sm justify-end px-4 sm:px-0"
                role="status"
                aria-live="polite">
                <ToastNotification
                    v-if="notificationStore.current"
                    :key="notificationStore.current.id"
                    :title="notificationStore.current.title"
                    :message="notificationStore.current.message"
                    :type="notificationStore.current.type"
                    :duration="notificationDuration"
                    @close="notificationStore.dismiss(notificationStore.current.id)" />
            </div>
        </div>
    </div>
</template>

<script setup lang="ts">
import { ref, onMounted, computed, onUnmounted } from 'vue'
import { useSignalR } from '@/composables/useSignalR'
import { Hub, IActiveTranslation, ISettings, ITheme, THEMES } from '@/ts'
import { useSettingStore } from '@/store/setting'
import { useInstanceStore } from '@/store/instance'
import { useNotificationStore } from '@/store/notification'
import useTranslationRequestStore from '@/store/translationRequest'

import ToastNotification from '@/components/common/ToastNotification.vue'
import AsideNavigation from '@/components/layout/AsideNavigation.vue'
import DropdownComponent from '@/components/common/DropdownComponent.vue'
import ThemeIcon from '@/components/icons/ThemeIcon.vue'
import MenuIcon from '@/components/icons/MenuIcon.vue'

const settingStore = useSettingStore()
const instanceStore = useInstanceStore()
const translationRequestStore = useTranslationRequestStore()
const notificationStore = useNotificationStore()
const notificationDuration = 2500
const signalR = useSignalR()
const themeDropdown = ref(false)
const settingHubConnection = ref<Hub>()
const requestHubConnection = ref<Hub>()

const onSettingUpdate = (setting: { key: keyof ISettings; value: string }) => {
    settingStore.storeSetting(setting.key, setting.value)
}

const onActiveTranslations = (activeTranslations: IActiveTranslation[]) => {
    translationRequestStore.setActiveTranslations(activeTranslations)
}

const setTheme = (theme: ITheme) => {
    instanceStore.storeTheme(theme)
    themeDropdown.value = false
}

const isConnectionLost = computed(() =>
    Object.values(signalR.state.hubs).some((hub) => hub.hasConnected && !hub.isConnected)
)

const isOpen = computed({
    get: () => instanceStore.getIsOpen,
    set: (value: boolean) => instanceStore.setIsOpen(value)
})

onMounted(async () => {
    await settingStore.applySettingsOnLoad()
    await instanceStore.applyVersionOnLoad()
    await translationRequestStore.fetchActiveTranslations()

    settingHubConnection.value = await signalR.connect('SettingUpdates', '/signalr/SettingUpdates')
    await settingHubConnection.value.joinGroup({ group: 'SettingUpdates' })
    settingHubConnection.value.on('SettingUpdate', onSettingUpdate)

    requestHubConnection.value = await signalR.connect(
        'TranslationRequests',
        '/signalr/TranslationRequests'
    )
    await requestHubConnection.value.joinGroup({ group: 'TranslationRequests' })
    requestHubConnection.value.on('ActiveTranslations', onActiveTranslations)
})

onUnmounted(async () => {
    settingHubConnection.value?.off('SettingUpdate', onSettingUpdate)
    requestHubConnection.value?.off('ActiveTranslations', onActiveTranslations)
})
</script>
