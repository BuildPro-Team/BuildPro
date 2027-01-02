import { RecordImage } from './RecordImage.jsx'
import { architecturalImages, architecturalSrcSet, projectCover } from './architecturalAssets.js'
import { t } from '../i18n/i18n.js'

/**
 * Local Architectural UI image (responsive WebP, explicit intrinsic size to avoid layout shift).
 * `priority` is for the one above-the-fold image of a screen; everything else loads lazily.
 * `decorative` images sit beside text that already names their subject, so they use empty alt text.
 */
export function ArchitecturalImage({ name, sizes, className = '', priority = false, decorative = false }) {
  const image = architecturalImages[name]
  if (!image) return null
  const base = import.meta.env.BASE_URL
  return (
    <img className={className} src={`${base}images/${image.path}-${image.widths[0]}.webp`}
      srcSet={architecturalSrcSet(image, base)} sizes={sizes} width={image.width} height={image.height}
      alt={decorative ? '' : t(image.alt)} loading={priority ? 'eager' : 'lazy'} fetchPriority={priority ? 'high' : 'auto'}
      decoding="async" draggable="false" />
  )
}

/** Illustrative cover for a Project: stable per Project, decorative, and never presented as a real site photo. */
export function ProjectCover({ projectId, sizes, className = '', priority = false }) {
  return <RecordImage kind="projects" id={projectId} className={className}
    fallback={<ArchitecturalImage name={projectCover(projectId)} sizes={sizes} className={className} priority={priority} decorative />} />
}
