import { acceptHMRUpdate, defineStore } from 'pinia'
import { IUseNotificationStore, NOTIFICATION_TYPE, NotificationType } from '@/ts'

export const useNotificationStore = defineStore('notification', {
    state: (): IUseNotificationStore => ({
        current: null,
        lastId: 0
    }),
    actions: {
        notify(type: NotificationType, title: string, message: string = ''): void {
            this.lastId++
            this.current = { id: this.lastId, type, title, message }
        },
        dismiss(id: number): void {
            if (this.current?.id === id) {
                this.current = null
            }
        },
        async trackSave(save: () => Promise<void>): Promise<void> {
            try {
                await save()
                this.notify(NOTIFICATION_TYPE.SUCCESS, 'Saved')
            } catch (error) {
                const response = error as { data?: { message?: string } } | undefined
                this.notify(
                    NOTIFICATION_TYPE.ERROR,
                    'Save failed',
                    response?.data?.message ?? 'The setting could not be saved.'
                )
                throw error
            }
        }
    }
})

if (import.meta.hot) {
    import.meta.hot.accept(acceptHMRUpdate(useNotificationStore, import.meta.hot))
}
