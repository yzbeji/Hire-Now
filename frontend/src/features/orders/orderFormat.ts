function parseUtc(value: string) {
    return new Date(/[zZ]|[+-]\d\d:?\d\d$/.test(value) ? value : `${value}Z`)
}

export function formatDateTime(value: string) {
    return parseUtc(value).toLocaleString()
}

export function formatDate(value: string) {
    return parseUtc(value).toLocaleDateString()
}

export function formatDateOnly(value: string) {
    return new Date(`${value}T00:00:00Z`).toLocaleDateString(undefined, {
    timeZone: 'UTC',
    })
}

export function formatPrice(value: number | null) {
    return value === null ? '—' : value.toLocaleString()
}

export function isPast(value: string) {
    return parseUtc(value).getTime() < Date.now()
}