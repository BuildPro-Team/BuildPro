import { RecordImage } from '../../components/RecordImage.jsx'
import { useEffect, useId, useRef } from 'react'
import { followLink } from '../../app/navigation.js'
import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { initials } from './managerPresentation.js'
import { requestTone } from './managerLabels.js'
import { statusLabel } from '../material-requests/materialRequestValidation.js'
import './manager-workspace.css'

// Shared presentation primitives for the Manager Architectural & Signature screens. They own layout and
// accessibility only; every page keeps its own data loading, permission checks and handlers.

const dayFormat = localDateFormat({ dateStyle: 'medium', timeZone: 'UTC' })
const instantFormat = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })
/** Date-only API value (YYYY-MM-DD) rendered as a calendar date without time-zone drift. */
export const Day = ({ value, fallback = '—' }) => value
  ? <time dateTime={value}>{dayFormat.format(new Date(value + 'T00:00:00Z'))}</time> : <>{t(fallback)}</>
export const Instant = ({ value, fallback = '—' }) => value
  ? <time dateTime={value}>{instantFormat.format(new Date(value))}</time> : <>{t(fallback)}</>

export function Eyebrow({ children }) {
  return <p className="aw-eyebrow"><span className="aw-eyebrow__bar" aria-hidden="true" /><span>{children}</span></p>
}

/** Editorial masthead: white 8-column card with gold eyebrow, display heading and lede, plus an optional aside. */
export function Masthead({ eyebrow, title, titleId, lede, badge, children, aside, wide = false }) {
  return <section className={`aw-masthead${aside ? '' : ' aw-masthead--solo'}${wide ? ' aw-masthead--wide' : ''}`} aria-labelledby={titleId}>
    <div className="aw-masthead__card">
      <div className="aw-masthead__top">{eyebrow && <Eyebrow>{eyebrow}</Eyebrow>}{badge}</div>
      <div className="aw-masthead__text">
        <h1 id={titleId} tabIndex={-1}>{title}</h1>
        {lede && <p className="aw-lede">{lede}</p>}
      </div>
      {children && <div className="aw-masthead__tools">{children}</div>}
    </div>
    {aside}
  </section>
}

/** Dark framed vignette with a local illustrative photograph; the image is decorative and labelled as illustrative. */
export function Vignette({ image = 'skylineTower', tag, title, children }) {
  return <aside className="aw-vignette">
    <ArchitecturalImage name={image} decorative sizes="(max-width: 1024px) 100vw, 33vw" className="aw-vignette__image" />
    <div className="aw-vignette__shade" aria-hidden="true" />
    <div className="aw-vignette__body">
      {tag && <span className="aw-vignette__tag"><bdi>{tag}</bdi></span>}
      {title && <p className="aw-vignette__title">{title}</p>}
      {children}
    </div>
  </aside>
}

/** Toggle chips (single choice). Uses native buttons with aria-pressed so state is not conveyed by colour alone. */
export function Chips({ label, options, value, onChange, className = '' }) {
  return <div className={`aw-chips ${className}`} role="group" aria-label={label}>
    {options.map(option => <button key={option.value} type="button" className={`aw-chip${option.tone ? ' aw-chip--' + option.tone : ''}`}
      aria-pressed={value === option.value} onClick={() => onChange(option.value)} disabled={option.disabled}>
      {option.label}{option.count !== undefined && <span className="aw-chip__count"> ({option.count})</span>}
    </button>)}
  </div>
}

export function Segmented({ label, options, value, onChange }) {
  return <div className="aw-segmented" role="group" aria-label={label}>
    {options.map(option => <button key={option.value} type="button" aria-pressed={value === option.value} onClick={() => onChange(option.value)}>
      {option.icon && <Symbol name={option.icon} size={16} />}<span>{option.label}</span>
    </button>)}
  </div>
}

export const Pill = ({ tone = 'neutral', children, mono = false }) =>
  <span className={`aw-pill aw-pill--${tone}${mono ? ' aw-pill--mono' : ''}`}>{children}</span>

export const RequestStatus = ({ status }) => <Pill tone={requestTone[status]}>{t(statusLabel(status))}</Pill>

export function Avatar({ name, userId, tone = 'soft', size = 'md' }) {
  return <span className={`aw-avatar aw-avatar--${tone} aw-avatar--${size}`} aria-hidden="true">
    <RecordImage kind="avatars" id={userId} className="bp-avatar-photo" fallback={initials(name)} />
  </span>
}

export function Mono({ children, className = '' }) { return <span className={`aw-mono ${className}`}><bdi>{children}</bdi></span> }

/** Short visual form of an identifier (first 4 … last 4); the full value stays available as text for assistive technology. */
export function ShortId({ value }) {
  if (!value) return null
  return <span className="aw-mono aw-shortid" title={value}><span aria-hidden="true">{value.slice(0, 4)}…{value.slice(-4)}</span><span className="sr-only">{value}</span></span>
}

export function Loading({ label }) {
  return <div className="aw-state" role="status" aria-live="polite"><span className="aw-spinner" aria-hidden="true" /><span>{t('Loading {label}…', { label })}</span></div>
}

/** Failure with a retry; 401/403/404 are presented as access/availability states rather than generic errors. */
export function Failure({ error, onRetry, retryLabel = 'Try again' }) {
  const denied = [403, 404].includes(error?.status)
  return <div className={`aw-state aw-state--${denied ? 'denied' : 'error'}`} role="alert">
    <Symbol name={denied ? 'lock' : 'error'} size={22} />
    <p>{t(error?.message ?? 'Something went wrong.')}</p>
    {onRetry && !denied && <button type="button" className="aw-btn aw-btn--secondary" onClick={onRetry}><Symbol name="refresh" size={16} /><span>{t(retryLabel)}</span></button>}
  </div>
}

export function ReadGate({ read, label, children }) {
  if (read.status === 'loading') return <Loading label={label} />
  if (read.status === 'error') return <Failure error={read.error} onRetry={read.reload} />
  return read.data ? children(read.data) : null
}

export function Empty({ title, message, icon = 'inventory2', children }) {
  return <div className="aw-empty" role="status">
    <span className="aw-empty__icon" aria-hidden="true"><Symbol name={icon} size={24} /></span>
    <p className="aw-empty__title">{title}</p>
    {message && <p className="aw-empty__message">{message}</p>}
    {children}
  </div>
}

export function Notice({ tone = 'info', children, action }) {
  return <div className={`aw-notice aw-notice--${tone}`} role={tone === 'error' ? 'alert' : 'status'}>
    <Symbol name={tone === 'error' ? 'error' : tone === 'warning' ? 'warning' : tone === 'success' ? 'checkCircle' : 'visibility'} size={18} />
    <div className="aw-notice__text">{children}</div>
    {action}
  </div>
}

export const LinkButton = ({ href, children, variant = 'secondary', icon, label }) =>
  <a className={`aw-btn aw-btn--${variant}`} href={href} onClick={followLink} aria-label={label}>{icon && <Symbol name={icon} size={16} />}<span>{children}</span></a>

/** Side drawer on a native modal <dialog>: focus moves in, Escape closes, focus returns to the opener. */
export function Drawer({ title, kicker, onClose, children, footer, tone = 'light', busy = false, wide = false }) {
  const dialog = useRef(null); const close = useRef(null); const id = useId()
  useEffect(() => {
    const prior = document.activeElement; const element = dialog.current
    element.showModal(); close.current?.focus()
    return () => { element.close(); if (prior?.isConnected) prior.focus() }
  }, [])
  return <dialog ref={dialog} className={`aw-drawer${wide ? ' aw-drawer--wide' : ''}`} aria-labelledby={id} aria-busy={busy}
    onCancel={event => { event.preventDefault(); if (!busy) onClose() }}
    onClick={event => { if (event.target === dialog.current && !busy) onClose() }}>
    <div className="aw-drawer__panel">
      <header className={`aw-drawer__header aw-drawer__header--${tone}`}>
        <div className="aw-drawer__heading">{kicker && <p className="aw-drawer__kicker">{kicker}</p>}<h2 id={id}>{title}</h2></div>
        <button ref={close} type="button" className="aw-icon-btn" onClick={onClose} disabled={busy} aria-label={t('Close')}><Symbol name="close" size={18} /></button>
      </header>
      <div className="aw-drawer__body">{children}</div>
      {footer && <footer className="aw-drawer__footer">{footer}</footer>}
    </div>
  </dialog>
}

/** Centered confirmation dialog. The confirm handler stays with the caller; pending state blocks duplicate submits. */
export function Dialog({ title, children, onCancel, actions, busy = false, tone = 'neutral' }) {
  const dialog = useRef(null); const id = useId()
  useEffect(() => {
    const prior = document.activeElement; const element = dialog.current
    element.showModal()
    const focusable = element.querySelector('textarea, input, select, button.aw-btn')
    focusable?.focus()
    return () => { element.close(); if (prior?.isConnected) prior.focus() }
  }, [])
  return <dialog ref={dialog} className={`aw-dialog aw-dialog--${tone}`} aria-labelledby={id} aria-busy={busy}
    onCancel={event => { event.preventDefault(); if (!busy) onCancel() }}>
    <h2 id={id}>{title}</h2>
    <div className="aw-dialog__body">{children}</div>
    <div className="aw-dialog__actions">{actions}</div>
  </dialog>
}

export function KeyValue({ label, children, mono = false }) {
  return <div className="aw-kv"><dt>{label}</dt><dd className={mono ? 'aw-mono' : undefined}>{children}</dd></div>
}

export function Pager({ page, onPage, label }) {
  if (!page || (page.totalPages < 2 && page.number <= 1)) return null
  return <nav className="aw-pager" aria-label={label}>
    <button type="button" className="aw-btn aw-btn--secondary" disabled={page.number <= 1} onClick={() => onPage(page.number - 1)}>
      <Symbol name="arrowBack" size={16} /><span>{t('Previous')}</span></button>
    <span className="aw-mono">{t('Page {page} of {total}', { page: page.number, total: Math.max(page.totalPages, page.number) })}</span>
    <button type="button" className="aw-btn aw-btn--secondary" disabled={page.number >= page.totalPages} onClick={() => onPage(page.number + 1)}>
      <span>{t('Next')}</span><Symbol name="arrowForward" size={16} /></button>
  </nav>
}
