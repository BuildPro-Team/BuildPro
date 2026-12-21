import { Icon } from '../../components/Icon.jsx'
import { t } from '../../i18n/i18n.js'
import { deliveryTimeline } from './deliveryTimeline.js'

const stateText = { done: 'Completed', current: 'Current step', upcoming: 'Not yet reached' }

// formatTime returns the page's own <time> element. Ordered list so assistive technology reads the steps in sequence; state is announced in text, not colour alone.
export function DeliveryTimeline({ shipment, formatTime }) {
  const steps = deliveryTimeline(shipment)
  if (!steps) return null
  return (
    <ol className="bp-timeline" aria-label={t('Shipment progress')}>
      {steps.map(step => (
        <li key={step.key} className={`bp-timeline__step bp-timeline__step--${step.state}`} aria-current={step.state === 'current' ? 'step' : undefined}>
          <span className="bp-timeline__marker"><Icon name={step.state === 'done' ? 'checkCircle' : step.icon} size={18} /></span>
          <span className="bp-timeline__text">
            <strong>{t(step.label)}</strong>
            <span className="sr-only">{t(stateText[step.state])}</span>
            {step.at && formatTime(step.at)}
            {step.progress && <span>{t('{received} of {total} lines received', step.progress)}</span>}
          </span>
        </li>
      ))}
    </ol>
  )
}
