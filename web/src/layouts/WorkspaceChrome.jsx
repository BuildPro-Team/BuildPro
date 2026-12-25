import { useContext } from 'react'
import { createPortal } from 'react-dom'
import { WorkspaceChromeContext } from './workspaceChromeContext.js'

export function WorkspaceActions({ children }) {
  const { actionTarget } = useContext(WorkspaceChromeContext) ?? {}
  return actionTarget ? createPortal(children, actionTarget) : children
}

export { WorkspaceActions as TopbarActions }
