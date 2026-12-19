import { useState } from 'react'
import { photos, photoSrcSet } from '../../components/visualAssets.js'
import { Symbol } from '../../components/Symbol.jsx'
import { t } from '../../i18n/i18n.js'
import { materialVisual } from './siteModel.js'

/**
 * Local illustrative image from the existing asset manifests (Architectural WebP or Unsplash AVIF/WebP).
 * Falls back to a typographic plate when the visual is unknown or the file fails to load, so layouts never break.
 * Images are decorative context: headings and labels carry the meaning, and nothing claims to show real deliveries.
 */
export function SiteVisual({ visual, label, className = '', sizes = '(max-width: 820px) 100vw, 33vw', priority = false, icon = 'layers' }) {
  const [failed, setFailed] = useState(false)
  const base = import.meta.env.BASE_URL
  const asset = visual?.set === 'photo' ? photos[visual.name] : null
  if (!asset || failed) return <span className={`sw-plate ${className}`} aria-hidden="true"><Symbol name={icon} size={28} />{label && <span className="sw-plate__label"><bdi>{label}</bdi></span>}</span>
  const webp = photoSrcSet(asset, 'webp', base)
  return <img className={`sw-visual ${className}`} src={`${base}images/${asset.path}-${asset.widths[0]}.webp`} srcSet={webp} sizes={sizes}
    width={asset.width} height={asset.height} alt="" loading={priority ? 'eager' : 'lazy'} fetchPriority={priority ? 'high' : 'auto'}
    decoding="async" draggable="false" onError={() => setFailed(true)} />
}

export const MaterialVisual = ({ category, name, className, sizes }) =>
  <SiteVisual visual={materialVisual(category, name)} label={category} className={className} sizes={sizes} icon="inventory2" />

export const ProjectVisual = ({ className, sizes, priority }) =>
  <SiteVisual visual={{ set: 'photo', name: 'roleSiteEngineer' }} className={className} sizes={sizes} priority={priority} icon="apartment" />

/** Caption that states the photograph is illustrative (never evidence of a real site, product or delivery). */
export const IllustrativeTag = () => <span className="sw-tag">{t('Illustrative image')}</span>
