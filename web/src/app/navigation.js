import { useSyncExternalStore } from 'react'

const routeEvent = 'buildpro:navigate'
export function navigate(path, { replace = false } = {}) {
  if (!path.startsWith('/') || path.startsWith('//')) return
  if (location.pathname === path) return
  history[replace ? 'replaceState' : 'pushState'](null, '', path)
  window.dispatchEvent(new Event(routeEvent))
}
const subscribe = listener => {
  window.addEventListener('popstate', listener); window.addEventListener(routeEvent, listener)
  return () => { window.removeEventListener('popstate', listener); window.removeEventListener(routeEvent, listener) }
}
export const usePath = () => useSyncExternalStore(subscribe, () => location.pathname)
export function followLink(event) {
  if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
  event.preventDefault(); navigate(new URL(event.currentTarget.href).pathname)
}
export function supplierPath(path) { return path === '/supplier-catalog' || path.startsWith('/supplier-catalog/') }
export function privatePath(path) {
  return path === '/' || path === '/catalog' || supplierPath(path) || path === '/projects'
    || /^\/projects\/[0-9a-f-]{36}(?:\/material-requests)?$/i.test(path)
    || /^\/material-requests\/[0-9a-f-]{36}$/i.test(path)
}
