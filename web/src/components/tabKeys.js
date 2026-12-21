// Keyboard model for an automatic-activation tablist (WAI-ARIA APG). Arrow keys follow the reading direction.
export function nextTabIndex(key, current, count, rtl = false) {
  if (count < 1) return null
  const forward = rtl ? 'ArrowLeft' : 'ArrowRight'
  const backward = rtl ? 'ArrowRight' : 'ArrowLeft'
  if (key === forward) return (current + 1) % count
  if (key === backward) return (current - 1 + count) % count
  if (key === 'Home') return 0
  if (key === 'End') return count - 1
  return null
}
