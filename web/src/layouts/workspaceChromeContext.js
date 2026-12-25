import { createContext, useContext, useLayoutEffect } from 'react'

export const WorkspaceChromeContext = createContext(null)

export function useWorkspacePageTitle(title) {
  const { path, setPageTitle } = useContext(WorkspaceChromeContext) ?? {}

  useLayoutEffect(() => {
    if (!setPageTitle || !title) return
    const entry = { path, title }
    setPageTitle(entry)
    return () => setPageTitle(current => current === entry ? null : current)
  }, [path, setPageTitle, title])
}

export function usePageTrail(items) {
  useWorkspacePageTitle(items?.at(-1)?.label)
}
