// Local Architectural UI imagery. Each file is served from web/public/images/architectural (never hotlinked).
// The images are AI-generated illustrations from the "BuildPro Enterprise UI/UX Redesign" Stitch project,
// retrieved through the authenticated Stitch connector on 2026-12-09 and re-encoded locally as WebP (metadata
// stripped). They are generic illustrative scenes: they never depict a BuildPro customer or one of its Projects.
// Human-readable provenance: web/public/images/CREDITS.md (kept in step by architecturalAssets.test.js).
export const stitchProject = 'https://stitch.withgoogle.com/projects/16126505899284422108'

export const architecturalImages = Object.freeze({
  loginTower: {
    path: 'architectural/login-tower', widths: [640, 896], width: 896, height: 1200,
    alt: 'Commercial tower under construction at golden hour', design: '01 · Premium Login',
  },
  skylineTower: {
    path: 'architectural/project-skyline-tower', widths: [640, 1280], width: 1280, height: 714,
    alt: 'Glass office tower rising behind tower cranes in a city centre', design: '03 · Projects Portfolio',
  },
  metroHub: {
    path: 'architectural/project-metro-hub', widths: [640, 1280], width: 1280, height: 714,
    alt: 'Arched transit station roof under construction above rail platforms', design: '03 · Projects Portfolio',
  },
  logisticsCampus: {
    path: 'architectural/project-logistics-campus', widths: [640, 1280], width: 1280, height: 714,
    alt: 'Aerial view of a logistics campus with solar roofs and loading docks', design: '03 · Projects Portfolio',
  },
  harborBridge: {
    path: 'architectural/project-harbor-bridge', widths: [640, 1280], width: 1280, height: 714,
    alt: 'Cable-stayed bridge over calm water at sunset', design: '03 · Projects Portfolio',
  },
})

export const architecturalFiles = image => image.widths.map(width => `${image.path}-${width}.webp`)
export const architecturalSrcSet = (image, base = '/') => image.widths.map(width => `${base}images/${image.path}-${width}.webp ${width}w`).join(', ')

// Projects have no stored image, so each one gets a stable illustrative cover chosen from its identifier.
// The same Project always shows the same cover; the cover is decorative and labelled as illustrative.
export const projectCoverKeys = Object.freeze(['skylineTower', 'metroHub', 'logisticsCampus', 'harborBridge'])
export function projectCover(projectId) {
  let hash = 0
  for (const character of String(projectId ?? '')) hash = (hash * 31 + character.codePointAt(0)) >>> 0
  return projectCoverKeys[hash % projectCoverKeys.length]
}
