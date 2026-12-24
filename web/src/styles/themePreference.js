import { useSyncExternalStore } from 'react'

const storageKey = 'buildpro.theme'
const modes = ['light', 'dark', 'system']
const listeners = new Set()

// The blocking head script restores the validated choice before React loads.
const getTheme = () => globalThis.document?.documentElement.dataset.theme ?? 'light'

export function setTheme(mode) {
  if (!modes.includes(mode)) return

  document.documentElement.dataset.theme = mode
  try { localStorage.setItem(storageKey, mode) } catch { /* Keep the choice for this page. */ }
  for (const listener of listeners) listener()
}

function subscribe(listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function useTheme() {
  return useSyncExternalStore(subscribe, getTheme, () => 'light')
}
