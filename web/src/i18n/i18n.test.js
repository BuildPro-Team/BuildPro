import { previewArabic } from '../admin-preview/ar.preview.js'
import assert from 'node:assert/strict'
import { readdirSync, readFileSync, statSync } from 'node:fs'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import test from 'node:test'
import { arabic, arabicPatterns } from './ar.js'
import { getDirection, getLanguage, localDateFormat, setLanguage, t } from './i18n.js'

const FSI = '\u2068'
const PDI = '\u2069'

test('English is the default, left-to-right language and text is returned unchanged', () => {
  assert.equal(getLanguage(), 'en')
  assert.equal(getDirection(), 'ltr')
  assert.equal(t('Sign in'), 'Sign in')
  assert.equal(t('Page {page} of {total}', { page: 2, total: 5 }), 'Page 2 of 5')
})

test('non-string values pass through so optional labels and elements can be wrapped safely', () => {
  const element = { type: 'span' }
  assert.equal(t(element), element)
  assert.equal(t(null), null)
  assert.equal(t(42), 42)
})

test('Arabic switches to right-to-left, translates and isolates inserted values', () => {
  setLanguage('ar')
  try {
    assert.equal(getDirection(), 'rtl')
    assert.equal(t('Sign in'), 'تسجيل الدخول')
    assert.equal(t('Notifications ({count} unread)'), 'الإشعارات ({count} غير مقروءة)')
    assert.equal(t('Notifications ({count} unread)', { count: 3 }), `الإشعارات (${FSI}3${PDI} غير مقروءة)`)
    assert.equal(t('Current Project'), 'المشروع الحالي')
    assert.equal(t('Material Listings'), 'قوائم المواد')
    assert.equal(t('Close inspector'), 'إغلاق لوحة التفاصيل')
    assert.equal(t('Remove {name}', { name: 'Lina Haddad' }), `إزالة ${FSI}Lina Haddad${PDI}`)
    assert.equal(t('Use at most 120 characters.'), `استخدم ${FSI}120${PDI} حرفًا كحد أقصى.`)
    assert.equal(t('Northgate Commercial Tower'), 'Northgate Commercial Tower', 'unknown text falls back to the source')
    assert.match(localDateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format(new Date('2026-12-08T00:00:00Z')), /2026/)
  } finally {
    setLanguage('en')
  }
})

test('unsupported languages are ignored', () => {
  setLanguage('fr')
  assert.equal(getLanguage(), 'en')
})

test('language initializes safely when reading storage is denied', async () => {
  const previous = Object.getOwnPropertyDescriptor(globalThis, 'localStorage')
  Object.defineProperty(globalThis, 'localStorage', {
    configurable: true,
    value: { getItem() { throw new Error('Storage access denied') } },
  })
  try {
    const language = await import('./i18n.js?denied-storage')
    assert.equal(language.getLanguage(), 'en')
    assert.equal(language.getDirection(), 'ltr')
  } finally {
    if (previous) Object.defineProperty(globalThis, 'localStorage', previous)
    else delete globalThis.localStorage
  }
})

test('Arabic dictionary lookups ignore inherited properties and non-string entries', () => {
  const nonStringKey = 'Test non-string translation'
  arabic[nonStringKey] = { type: 'span' }
  setLanguage('ar')
  try {
    for (const key of ['constructor', '__proto__', 'prototype', 'toString', 'hasOwnProperty', nonStringKey]) {
      assert.equal(t(key), key)
    }
    assert.equal(t('Projects'), 'المشاريع')
  } finally {
    delete arabic[nonStringKey]
    setLanguage('en')
  }
})

test('every literal t() key in the Web source has an Arabic translation', () => {
  const sourceRoot = fileURLToPath(new URL('..', import.meta.url))
  const files = []
  const walk = folder => readdirSync(folder).forEach(name => {
    const path = join(folder, name)
    if (statSync(path).isDirectory()) walk(path)
    else if (/\.(js|jsx)$/.test(name) && !name.includes('.test.')) files.push(path)
  })
  walk(sourceRoot)
  const brand = new Set(['BuildPro', 'BuildPro.Api']) // Product and service names stay untranslated.
  const missing = new Set()
  for (const file of files) {
    for (const [, , key] of readFileSync(file, 'utf8').matchAll(/\bt\((['"])((?:\\.|(?!\1).)*?)\1/g)) {
      const text = key.replace(/\\(['"\\])/g, '$1')
      const previewFile = /[\\/]admin-preview[\\/]/.test(file)
      if (!brand.has(text) && !Object.hasOwn(arabic, text) && !(previewFile && Object.hasOwn(previewArabic, text)) && !arabicPatterns.some(([pattern]) => pattern.test(text))) missing.add(text)
    }
  }
  assert.deepEqual([...missing], [])
})

test('translation parameters are text, never React elements (which would render "[object Object]")', () => {
  const sourceRoot = fileURLToPath(new URL('..', import.meta.url))
  const offenders = []
  const walk = folder => readdirSync(folder).forEach(name => {
    const path = join(folder, name)
    if (statSync(path).isDirectory()) return walk(path)
    if (!name.endsWith('.jsx')) return
    const source = readFileSync(path, 'utf8')
    // Helpers that return JSX in this codebase: time(), and inline elements such as <time>/<strong>.
    for (const [call] of source.matchAll(/\bt\((['"])(?:\.|(?!\1).)*?\1, \{[^}]*?:\s*(?:time\(|<)[^}]*\}\)/g)) offenders.push(`${name}: ${call.slice(0, 80)}`)
  })
  walk(sourceRoot)
  assert.deepEqual(offenders, [])
})
