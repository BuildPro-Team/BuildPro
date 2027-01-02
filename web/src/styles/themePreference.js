import { useSyncExternalStore } from 'react'

const storageKey = 'buildpro.theme'
const modes = ['light', 'dark', 'system']
const listeners = new Set()

function storedTheme() {
  try {
    const value = globalThis.localStorage?.getItem(storageKey)
    if (modes.includes(value)) return value
  } catch { /* Local persistence may be unavailable. */ }
  return 'light'
}

let theme = storedTheme()

export function applyDocumentTheme() {
  if (globalThis.document) document.documentElement.dataset.theme = theme
}

export function setTheme(value) {
  if (!modes.includes(value) || theme === value) return
  theme = value
  applyDocumentTheme()
  try { globalThis.localStorage?.setItem(storageKey, value) } catch { /* Keep the in-memory choice. */ }
  for (const listener of listeners) listener()
}

const getTheme = () => theme
function subscribe(listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export const useTheme = () => useSyncExternalStore(subscribe, getTheme, () => 'light')
