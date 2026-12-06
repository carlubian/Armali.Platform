import { fallbackLanguage } from './i18n'

export const householdTimeZone = 'Europe/Madrid'

/** `dd MMM yyyy` in the household time zone, for example `06 Dec 2026`. */
export function formatDate(value: Date | string, language = fallbackLanguage): string {
  return new Intl.DateTimeFormat(language, {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    timeZone: householdTimeZone,
  }).format(typeof value === 'string' ? new Date(value) : value)
}

export function formatNumber(value: number, language = fallbackLanguage): string {
  return new Intl.NumberFormat(language).format(value)
}

/** The hour of the day (0–23) in the household time zone. */
export function householdHour(now: Date = new Date()): number {
  const hour = new Intl.DateTimeFormat('en-GB', {
    hour: '2-digit',
    hourCycle: 'h23',
    timeZone: householdTimeZone,
  }).format(now)
  return Number(hour)
}

/** `14 Aug 2025, 19:42` in the household time zone. */
export function formatDateTime(
  value: Date | string,
  language = fallbackLanguage,
): string {
  return new Intl.DateTimeFormat(language, {
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
    timeZone: householdTimeZone,
  }).format(typeof value === 'string' ? new Date(value) : value)
}
