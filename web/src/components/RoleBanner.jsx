import { Icon } from './Icon.jsx'
import { Photo } from './Photo.jsx'
import { roleIdentity } from './visualAssets.js'
import { t } from '../i18n/i18n.js'

const defaultSizes = '(max-width: 820px) 100vw, min(1352px, 100vw - 288px)'

/**
 * Role identity band: one local photograph under a navy overlay, the role's icon badge and a caller-supplied
 * heading. `variant="cover"` is the taller Account hero; every role shares the same component and styling and
 * only the photo and copy change. Roles without a visual identity get the same band without a photo or badge.
 */
export function RoleBanner({ role, children, className = '', variant = 'band', sizes = defaultSizes }) {
  const identity = roleIdentity(role)
  const classes = ['bp-role-banner', `bp-role-banner--${variant}`, identity ? `bp-role-banner--${identity.tone}` : 'bp-role-banner--plain', className]
  return (
    <div className={classes.filter(Boolean).join(' ')} data-role={identity ? role : undefined}>
      {identity && <Photo name={identity.photo} className="bp-role-banner__photo" sizes={sizes} priority decorative />}
      <div className="bp-role-banner__content">
        {identity && <span className="bp-role-banner__badge"><Icon name={identity.icon} size={16} />{t(identity.label)}</span>}
        {children}
      </div>
    </div>
  )
}

export function RoleIcon({ role, size = 20 }) {
  const identity = roleIdentity(role)
  return <span className={`bp-role-icon bp-role-icon--${identity?.tone ?? 'navy'}`}><Icon name={identity?.icon ?? 'account'} size={size} /></span>
}
