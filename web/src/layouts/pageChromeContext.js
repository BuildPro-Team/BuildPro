import { createContext, useContext, useEffect } from 'react'

// Lets a page describe the top-bar breadcrumb and place its primary action in the top bar (as the designs show)
// while the page keeps ownership of the action's permission check, state and handler.
export const PageChromeContext = createContext({ setTrail: () => {}, actions: null })

/**
 * Replace the breadcrumb segments after "BuildPro" for the current page. Items are already-translated labels;
 * an item may carry an `href` for an existing route and an `ariaLabel` that contains its visible label.
 * `{ workspace: true }` stands for the viewer's role workspace segment. Stored names pass through unchanged.
 */
export function usePageTrail(items) {
  const { setTrail } = useContext(PageChromeContext)
  const key = items ? JSON.stringify(items) : null
  useEffect(() => {
    if (!key) return undefined
    setTrail(JSON.parse(key))
    return () => setTrail(null)
  }, [key, setTrail])
}
