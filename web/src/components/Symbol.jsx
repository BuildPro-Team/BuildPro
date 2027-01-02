import { materialSymbols } from './materialSymbols.js'

// Icons that point along the reading direction; they mirror in right-to-left layouts (see .bp-symbol--directional).
const directional = new Set(['arrowForward', 'arrowBack', 'chevronRight', 'dockToRight', 'dockToLeft', 'logout'])

/**
 * Decorative Material Symbols Outlined icon rendered as inline SVG (local path data, no icon font).
 * `filled` selects the FILL=1 variant used for the active navigation item in the designs.
 * Icons are hidden from assistive technology; the adjacent text or the control's label names the action.
 */
export function Symbol({ name, size = 20, filled = false, className = '' }) {
  const glyph = materialSymbols[name]
  if (!glyph) return null
  const classes = ['bp-symbol', directional.has(name) && 'bp-symbol--directional', className].filter(Boolean).join(' ')
  return (
    <svg className={classes} width={size} height={size} viewBox="0 -960 960 960" fill="currentColor"
      aria-hidden="true" focusable="false">
      <path d={glyph[filled ? 1 : 0]} />
    </svg>
  )
}
