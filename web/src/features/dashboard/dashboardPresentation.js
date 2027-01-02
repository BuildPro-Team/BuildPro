// Presentation-only helpers for the Architectural UI dashboards. Counts and permissions come from the API.

export const managerLayouts = Object.freeze(['executive', 'command', 'site'])
// The Executive Dashboard is the default Manager presentation; Explorations A (command) and C (site) are
// alternatives. The choice lasts for the browser tab's session in memory only (never persisted to storage).
let managerLayout = 'executive'
export const getManagerLayout = () => managerLayout
export function setManagerLayout(value) { if (managerLayouts.includes(value)) managerLayout = value }

/** Time-of-day greeting key for the viewer's local clock. */
export function greetingKey(date = new Date()) {
  const hour = date.getHours()
  return hour >= 5 && hour < 12 ? 'Good morning, {name}' : hour >= 12 && hour < 18 ? 'Good afternoon, {name}' : 'Good evening, {name}'
}

/** First given name for a greeting; falls back to the full name for single-word names. */
export const firstName = fullName => (fullName ?? '').trim().split(/\s+/)[0] || ''

export const countsOf = metrics => new Map(metrics.map(metric => [metric.key, metric.count]))

/** Share of each task lifecycle state, as flex weights for the stacked bar (overdue is not a state). */
export const taskStateKeys = Object.freeze([
  ['tasksCompleted', 'Completed', 'primary'],
  ['tasksInProgress', 'In progress', 'accent'],
  ['tasksNotStarted', 'Not started', 'neutral'],
])
export const hasTaskCounts = counts => taskStateKeys.every(([key]) => counts.has(key))
