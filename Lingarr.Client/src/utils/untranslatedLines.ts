const MAX_NAME_WORDS = 3

function clean(text: string): string {
    return text
        .replace(/<[^>]+>|\{[^}]*\}/g, ' ')
        .replace(/\s+/g, ' ')
        .trim()
}

export function isUntranslated(source: string, target: string): boolean {
    const cleanSource = clean(source)
    if (!/\p{L}/u.test(cleanSource)) {
        return false
    }
    if (
        cleanSource.toUpperCase() === cleanSource &&
        cleanSource.split(' ').length <= MAX_NAME_WORDS
    ) {
        return false
    }
    return cleanSource.toLowerCase() === clean(target).toLowerCase()
}
