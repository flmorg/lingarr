const timeZone =
    document.querySelector('meta[name="lingarr-timezone"]')?.getAttribute('content') || undefined

/**
 * Formats a date string into a more readable format.
 * @example
 * formatDate("2025-01-01") // "1 Jan 2025"
 */
export const formatDate = (dateString: string | Date) => {
    const options: Intl.DateTimeFormatOptions = {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        timeZone
    }

    return new Date(dateString).toLocaleDateString(undefined, options)
}

/**
 * Formats a date string into a more readable format, including the time of day.
 * @example
 * formatDateTime("2025-01-01T13:45:00Z") // "1 Jan 2025, 13:45"
 */
export const formatDateTime = (dateString: string | Date) => {
    const options: Intl.DateTimeFormatOptions = {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: 'numeric',
        minute: 'numeric',
        timeZone
    }

    return new Date(dateString).toLocaleString(undefined, options)
}

/**
 * Formats a date string into the time of day alone.
 * @example
 * formatTime("2025-01-01T13:45:07Z") // "13:45:07"
 */
export const formatTime = (dateString: string | Date) => {
    const options: Intl.DateTimeFormatOptions = {
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
        hourCycle: 'h23',
        timeZone
    }

    return new Date(dateString).toLocaleTimeString(undefined, options)
}

/**
 * Formats a length of time in milliseconds into its two largest units.
 * @example
 * formatDuration(432000) // "7m 12s"
 */
export const formatDuration = (milliseconds: number) => {
    const totalSeconds = Math.max(0, Math.round(milliseconds / 1000))
    const hours = Math.floor(totalSeconds / 3600)
    const minutes = Math.floor((totalSeconds % 3600) / 60)
    const seconds = totalSeconds % 60
    if (hours > 0) {
        return `${hours}h ${minutes}m`
    }
    if (minutes > 0) {
        return `${minutes}m ${seconds}s`
    }
    return `${seconds}s`
}

/**
 * Formats a date-only string into a short day label.
 * The value carries no time of day, so it is not converted between time zones.
 * @example
 * formatDayLabel("2025-01-01") // "1 Jan"
 */
export const formatDayLabel = (dateString: string) => {
    const options: Intl.DateTimeFormatOptions = {
        month: 'short',
        day: 'numeric'
    }

    return new Date(`${dateString}T00:00:00`).toLocaleDateString(undefined, options)
}

export const formatRelativeTime = (dateString: string | Date, now: number = Date.now()) => {
    const seconds = Math.max(0, Math.floor((now - new Date(dateString).getTime()) / 1000))
    const minutes = Math.floor(seconds / 60)
    const hours = Math.floor(minutes / 60)
    const days = Math.floor(hours / 24)

    if (seconds < 60) {
        return 'just now'
    }
    if (minutes < 60) {
        return `${minutes}m ago`
    }
    if (hours < 24) {
        return `${hours}h ago`
    }
    if (days < 30) {
        return `${days}d ago`
    }
    return formatDate(dateString)
}
