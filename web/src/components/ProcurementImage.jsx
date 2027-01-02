import { RecordImage } from './RecordImage.jsx'
import { useState } from 'react'
import { materialImageKey, procurementImages, procurementSrcSet, supplierCover } from './materialImagery.js'
import { Symbol } from './Symbol.jsx'
import { t } from '../i18n/i18n.js'

/**
 * Local illustrative procurement photograph (responsive WebP, intrinsic size to avoid layout shift, lazy by default).
 * Unknown names and failed loads fall back to a typographic plate, so no layout depends on a photograph existing.
 */
export function ProcurementImage({ name, sizes = '(max-width: 820px) 100vw, 33vw', className = '', priority = false, decorative = true, label, icon = 'inventory2' }) {
  const [failed, setFailed] = useState(false)
  const asset = procurementImages[name]
  if (!asset || failed) return <span className={`pcw-plate ${className}`} aria-hidden="true"><Symbol name={icon} size={28} />{label && <span className="pcw-plate__label"><bdi>{label}</bdi></span>}</span>
  const base = import.meta.env.BASE_URL
  return <img className={`pcw-image ${className}`} src={`${base}images/${asset.path}-${asset.widths[0]}.webp`} srcSet={procurementSrcSet(asset, base)}
    sizes={sizes} width={asset.width} height={asset.height} alt={decorative ? '' : t(asset.alt)} loading={priority ? 'eager' : 'lazy'}
    fetchPriority={priority ? 'high' : 'auto'} decoding="async" draggable="false" onError={() => setFailed(true)} />
}

/** Material photograph chosen from category and name; a category the photography does not cover shows a plate. */
export function MaterialPhoto({ category, name, className, sizes, id, kind = 'materials', supplierId, badge }) {
  return <RecordImage kind={kind} id={id} supplierId={supplierId} className={`pcw-image ${className ?? ''}`} badge={badge}
    fallback={<ProcurementImage name={materialImageKey(category, name)} label={category} className={className} sizes={sizes} icon="inventory2" />} />
}

/** Stable illustrative cover for a supplier; decorative and never presented as the supplier's own facility. */
export const SupplierCoverImage = ({ supplierId, className, sizes, priority }) =>
  <ProcurementImage name={supplierCover(supplierId)} className={className} sizes={sizes} priority={priority} icon="storefront" />

/** Caption stating that procurement photography is illustrative only. */
export const IllustrativeLabel = ({ children }) => <span className="pcw-illustrative">{children ?? t('Illustrative image')}</span>
