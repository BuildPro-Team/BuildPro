import { emptyIllustration } from './statusTone.js'

/**
 * Shared empty state: a decorative local illustration, a short title, optional guidance and action.
 * `as` keeps an existing heading level where a page already exposed one; `role` keeps live-region
 * semantics where the previous notice announced the empty result.
 */
export function EmptyState({ title, message, variant = 'records', action, as: Title = 'p', role, compact = false }) {
  return (
    <div className={`bp-empty${compact ? ' bp-empty--compact' : ''}`} role={role}>
      <img className="bp-empty__art" src={`${import.meta.env.BASE_URL}images/${emptyIllustration(variant)}`}
        alt="" width="160" height="120" decoding="async" draggable="false" />
      <Title className="bp-empty__title">{title}</Title>
      {message && <p className="bp-empty__message">{message}</p>}
      {action}
    </div>
  )
}
