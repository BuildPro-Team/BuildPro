import { Icon } from './Icon.jsx'

const aliases = {
  apartment: 'building', arrowBack: 'chevronLeft', arrowForward: 'chevronRight', assignment: 'clipboardCheck',
  calendarToday: 'calendar', description: 'rfq', engineering: 'hardHat',
  error: 'alertCircle', event: 'calendar', groups: 'users', inventory2: 'package', localShipping: 'delivery',
  notifications: 'bell', person: 'account', receiptLong: 'orders', requestQuote: 'rfq',
  schedule: 'clock', storefront: 'store', taskAlt: 'checkCircle', warning: 'alertCircle',
}

export function Symbol({ name, ...props }) {
  return <Icon name={Object.hasOwn(aliases, name) ? aliases[name] : name} {...props} />
}
