import { photos, photoSrcSet } from './visualAssets.js'
import { t } from '../i18n/i18n.js'

/**
 * Responsive local photograph: AVIF first, WebP fallback, explicit intrinsic size to avoid layout shift.
 * `priority` is for the one above-the-fold image of a screen; everything else loads lazily.
 * `decorative` photos sit beside a heading that already names their subject, so they use empty alt text.
 */
export function Photo({ name, sizes, className = '', priority = false, decorative = false }) {
  const photo = photos[name]
  if (!photo) return null
  const base = import.meta.env.BASE_URL
  return (
    <picture className={className}>
      <source type="image/avif" srcSet={photoSrcSet(photo, 'avif', base)} sizes={sizes} />
      <source type="image/webp" srcSet={photoSrcSet(photo, 'webp', base)} sizes={sizes} />
      <img src={`${base}images/${photo.path}-${photo.widths[0]}.webp`} width={photo.width} height={photo.height}
        alt={decorative ? '' : t(photo.alt)} loading={priority ? 'eager' : 'lazy'} fetchPriority={priority ? 'high' : 'auto'}
        decoding="async" draggable="false" />
    </picture>
  )
}
