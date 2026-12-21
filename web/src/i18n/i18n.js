import { useSyncExternalStore } from 'react'
import { arabic, arabicPatterns } from './ar.js'

// One shared bilingual application: English (default, LTR) and Arabic (RTL).
// English source text is the translation key, so untranslated text safely falls back to English.
export const STORAGE_KEY = 'buildpro.language'
export const LANGUAGES = {
  en: { dir: 'ltr', name: 'English', locale: 'en' },
  // Arabic wording with Western digits keeps quantities, prices and identifiers consistent with API values.
  ar: { dir: 'rtl', name: 'العربية', locale: 'ar-u-nu-latn' },
}

const listeners = new Set()
let current = readStoredLanguage()

function storage() {
  try { return typeof localStorage === 'undefined' ? null : localStorage } catch { return null }
}

function readStoredLanguage() {
  try {
    const value = storage()?.getItem(STORAGE_KEY)
    return Object.hasOwn(LANGUAGES, value ?? '') ? value : 'en'
  } catch {
    // A denied preference read must never prevent the sign-in UI from loading.
    return 'en'
  }
}

export const getLanguage = () => current
export const getDirection = () => LANGUAGES[current].dir
export const getLocale = () => LANGUAGES[current].locale

/** Mirror the active language on <html lang dir> for assistive technology, fonts and logical CSS. */
export function applyDocumentLanguage(doc = typeof document === 'undefined' ? null : document) {
  if (!doc) return
  doc.documentElement.lang = current
  doc.documentElement.dir = getDirection()
}

export function setLanguage(language) {
  if (!Object.hasOwn(LANGUAGES, language) || language === current) return
  current = language
  try { storage()?.setItem(STORAGE_KEY, language) } catch { /* Preference persistence is best-effort. */ }
  applyDocumentLanguage()
  listeners.forEach(listener => listener())
}

export function subscribeLanguage(listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

/** Re-render on language change without remounting, so sessions and in-progress work are kept. */
export const useLanguage = () => useSyncExternalStore(subscribeLanguage, getLanguage, () => 'en')

// In right-to-left text, each inserted value is wrapped in FSI…PDI (Unicode bidi isolates) so English names,
// identifiers, emails and numbers keep their own order without reordering the surrounding Arabic sentence.
const FSI = '\u2068'
const PDI = '\u2069'
const interpolate = (text, params, isolate = false) => params
  ? text.replace(/\{(\w+)\}/g, (match, key) => Object.hasOwn(params, key)
    ? (isolate ? `${FSI}${params[key]}${PDI}` : String(params[key])) : match)
  : text

/**
 * Translate English UI text. Non-string values (elements, numbers, null) pass through unchanged so
 * render sites can wrap optional labels safely. Unknown text falls back to English.
 */
export function t(text, params) {
  if (typeof text !== 'string') return text
  if (current === 'en' || text.trim() === '') return interpolate(text, params)
  if (Object.hasOwn(arabic, text) && typeof arabic[text] === 'string') {
    return interpolate(arabic[text], params, true)
  }
  for (const [pattern, replacement] of arabicPatterns) {
    const match = text.match(pattern)
    if (match) return interpolate(replacement.replace(/\$(\d)/g, (_, index) => `${FSI}${match[Number(index)]}${PDI}`), params, true)
  }
  return interpolate(text, params, true)
}

const formatters = new Map()
/** Locale-aware Intl.DateTimeFormat facade; the locale is resolved when formatting, not when created. */
export function localDateFormat(options) {
  return {
    format(value) {
      const key = getLocale() + JSON.stringify(options)
      if (!formatters.has(key)) formatters.set(key, new Intl.DateTimeFormat(getLocale(), options))
      return formatters.get(key).format(value)
    },
  }
}

export const formatNumber = value => Number(value).toLocaleString(getLocale())
