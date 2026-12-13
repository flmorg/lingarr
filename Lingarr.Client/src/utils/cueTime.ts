export function formatCueTime(milliseconds: number): string {
    const pad = (value: number, size: number) => String(value).padStart(size, '0')
    const hours = Math.floor(milliseconds / 3600000)
    const minutes = Math.floor((milliseconds % 3600000) / 60000)
    const seconds = Math.floor((milliseconds % 60000) / 1000)
    return `${pad(hours, 2)}:${pad(minutes, 2)}:${pad(seconds, 2)},${pad(milliseconds % 1000, 3)}`
}
