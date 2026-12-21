import { statusTone } from './statusTone.js'

// Shared status pill: text label plus a tone dot, so status is never conveyed by colour alone.
export function StatusBadge({ status, children }) {
  return <span className={`project-status bp-status bp-status--${statusTone(status)}`}>{children}</span>
}
