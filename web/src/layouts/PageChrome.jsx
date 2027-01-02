import { useContext } from 'react'
import { createPortal } from 'react-dom'
import { PageChromeContext } from './pageChromeContext.js'

/** Render the page's primary action(s) into the shell top bar; the page keeps the permission check and handler. */
export function TopbarActions({ children }) {
  const { actions } = useContext(PageChromeContext)
  return actions ? createPortal(children, actions) : null
}
