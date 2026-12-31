import { RecordImage } from './RecordImage.jsx'
import { Photo } from './Photo.jsx'
import { Symbol } from './Symbol.jsx'
import { t } from '../i18n/i18n.js'

export function ProcurementImage({ sizes, className = '', priority = false }) {
  return <Photo name="roleProcurement" className={`pcw-image ${className}`} sizes={sizes} priority={priority} decorative />
}

export function MaterialPhoto({ category, className = '', id, supplierId, kind = 'materials' }) {
  const fallback = <span className={`pcw-plate ${className}`} aria-hidden="true">
    <Symbol name="inventory2" size={28} />
    {category && <span className="pcw-plate__label"><bdi>{category}</bdi></span>}
  </span>
  return <RecordImage kind={kind} id={id} supplierId={supplierId} className={`pcw-image ${className}`}
    alt={t(kind === 'materials' ? 'Material image' : 'Product image')} fallback={fallback} />
}

export const SupplierCoverImage = ({ className, sizes, priority }) =>
  <Photo name="roleSupplier" className={className} sizes={sizes} priority={priority} decorative />

export const IllustrativeLabel = ({ children }) => <span className="pcw-illustrative">{children ?? t('Illustrative image')}</span>
