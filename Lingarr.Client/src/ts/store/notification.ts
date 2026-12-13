export const NOTIFICATION_TYPE = {
    SUCCESS: 'success',
    ERROR: 'error',
    INFO: 'info'
} as const

export type NotificationType = (typeof NOTIFICATION_TYPE)[keyof typeof NOTIFICATION_TYPE]

export interface INotification {
    id: number
    type: NotificationType
    title: string
    message: string
}

export interface IUseNotificationStore {
    current: INotification | null
    lastId: number
}
