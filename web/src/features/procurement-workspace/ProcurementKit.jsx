import { useId } from 'react'
import { ProcurementImage, IllustrativeLabel } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { getLocale, t } from '../../i18n/i18n.js'
import { formatDecimal } from '../manager-workspace/managerPresentation.js'
import { Eyebrow, Instant, Pill } from '../manager-workspace/ManagerKit.jsx'
import { deadlineState, deadlineTone, remainingLabel } from './procurementModel.js'
import '../site-engineer-workspace/site-workspace.css'
import './procurement-workspace.css'

// Shared procurement-domain presentation for the Procurement Officer and Supplier architectural screens.
// Components own layout and accessibility only; pages keep their data loading, permissions and handlers.

/** Photographic hero: editorial text panel beside an illustrative, clearly labelled photograph. */
export function PhotoHero({ image, eyebrow, title, titleId, lede, children, caption, aside }) {
  return <section className="pcw-hero" aria-labelledby={titleId}>
    <div className="pcw-hero__text">
      {eyebrow && <Eyebrow>{eyebrow}</Eyebrow>}
      <h1 id={titleId} tabIndex={-1}>{title}</h1>
      {lede && <p className="aw-lede">{lede}</p>}
      {children}
    </div>
    <figure className="pcw-hero__media">
      <ProcurementImage name={image} priority sizes="(max-width: 1100px) 100vw, 42vw" icon="storefront" />
      <figcaption className="pcw-hero__caption"><IllustrativeLabel />{caption}</figcaption>
    </figure>
    {aside}
  </section>
}

/** Server totals: every value is a complete authorized count, labelled so it is not read as a page summary. */
export function StatRow({ items, note }) {
  return <div className="pcw-stats">
    <dl className="pcw-stats__row">{items.map(item => <div key={item.key} className={item.alert ? 'pcw-stat pcw-stat--alert' : 'pcw-stat'}>
      <dt>{item.label}</dt><dd className="aw-mono">{item.value}</dd>
    </div>)}</dl>
    {note && <p className="aw-small aw-muted">{note}</p>}
  </div>
}

/** Deadline pill with a coarse countdown; past deadlines read as closed for responses. */
export function DeadlineTag({ deadline, now }) {
  const { state, hours } = deadlineState(deadline, now)
  const left = remainingLabel(hours)
  return <span className="pcw-deadline">
    <Pill tone={deadlineTone[state]}>{state === 'PASSED' ? t('Deadline passed') : state === 'SOON' ? t('Closing soon') : t('Open')}</Pill>
    <span className="aw-small aw-muted"><Instant value={deadline} />{left && <> · {t(left.key, left.params)}</>}</span>
  </span>
}

/** Exact decimal amount with currency; never converted between currencies. */
export const Money = ({ value, currency, strong = false }) => value == null
  ? <span className="aw-muted">—</span>
  : <span className={`aw-mono${strong ? ' aw-strong' : ''}`}><bdi>{currency} {formatDecimal(value, { locale: getLocale(), minFraction: 2 })}</bdi></span>

export const Quantity = ({ value, unit }) => <span className="aw-mono"><bdi>{formatDecimal(value, { locale: getLocale() })}{unit ? ` ${unit}` : ''}</bdi></span>

/** Numbered stage rail for multi-step workflows; stages before the current one can be revisited. */
export function StageRail({ label, stages, current, onSelect }) {
  return <ol className="pcw-stages" aria-label={label}>{stages.map((stage, index) => {
    const state = index < current ? 'done' : index === current ? 'current' : 'upcoming'
    return <li key={stage.key} className={`pcw-stage pcw-stage--${state}`} aria-current={state === 'current' ? 'step' : undefined}>
      <button type="button" disabled={index > current || !onSelect} onClick={() => onSelect?.(index)}>
        <span className="pcw-stage__index aw-mono" aria-hidden="true">{state === 'done' ? <Symbol name="checkCircle" size={16} /> : String(index + 1).padStart(2, '0')}</span>
        <span className="pcw-stage__text"><span className="pcw-stage__title">{stage.title}</span>{stage.hint && <span className="aw-small aw-muted">{stage.hint}</span>}</span>
      </button>
    </li>
  })}</ol>
}

/** Text input for a decimal quantity or price with an attached, announced validation message. */
export function DecimalField({ label, value, onChange, error, disabled, hint, maxLength = 19, mode = 'decimal' }) {
  const id = useId()
  return <div className={`aw-field pcw-decimal${error ? ' pcw-decimal--invalid' : ''}`}>
    <label htmlFor={id}>{label}</label>
    <input id={id} inputMode={mode} autoComplete="off" spellCheck="false" maxLength={maxLength} value={value} disabled={disabled}
      aria-invalid={Boolean(error)} aria-describedby={error ? `${id}-error` : hint ? `${id}-hint` : undefined}
      onChange={event => onChange(event.target.value)} />
    {hint && !error && <span id={`${id}-hint`} className="aw-small aw-muted">{hint}</span>}
    {error && <span id={`${id}-error`} className="aw-field-error">{t(error)}</span>}
  </div>
}

/** Horizontal share bar for one quantity within another (display only). */
export function ShareBar({ value, label, tone = 'primary' }) {
  return <span className="pcw-bar" role="img" aria-label={label}><span className={`pcw-bar__fill pcw-bar__fill--${tone}`} style={{ inlineSize: `${value}%` }} /></span>
}

/** Card media slot with an "Illustrative" tag over the photograph. */
export function CardMedia({ children }) {
  return <div className="pcw-card-media">{children}<span className="pcw-card-media__tag"><IllustrativeLabel /></span></div>
}
