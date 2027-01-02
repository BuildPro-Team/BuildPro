// Local procurement photography: material categories, illustrative supplier facilities and logistics scenes.
// Each file is served from web/public/images/procurement (never hotlinked). The images are AI-generated illustrations
// embedded in the "Procurement & Supplier" Google Stitch export supplied for this project (2026-12-11), decoded and
// re-encoded locally as WebP with Chrome's encoder. They are illustrative only: they never show a real product,
// inventory, supplier facility, shipment or delivery. Provenance: web/public/images/CREDITS.md (checked by tests).

export const procurementDesignSource = 'Procurement & Supplier Stitch export (PO-01 – SU-08)'

const image = (file, alt, width = 720, height = 537) =>
  Object.freeze({ path: `procurement/${file}`, widths: [400, width], width, height, alt })
const wide = (file, alt) => image(file, alt, 900, 502)

export const procurementImages = Object.freeze({
  steelRebar: image('material-steel-rebar', 'Bundled steel reinforcement bars stacked in a yard'),
  structuralSteel: image('material-structural-steel', 'Bolted structural steel beam connection under a glazed roof'),
  concrete: image('material-concrete', 'Close-up of a smooth cast concrete wall surface'),
  aggregates: image('material-aggregates', 'Pile of crushed stone aggregate'),
  glass: image('material-architectural-glass', 'Glass curtain wall facade reflecting the sky'),
  timberCladding: image('material-timber-cladding', 'Close-up of laminated timber cladding panels'),
  timber: image('material-timber', 'Stacked sawn timber beams on pallets'),
  waterproofing: image('material-waterproofing', 'Close-up of a bituminous waterproofing membrane edge'),
  masonry: image('material-masonry', 'Stacked grey concrete masonry blocks'),
  insulation: image('material-insulation', 'Mineral wool insulation boards fixed to a block wall'),
  materialSamples: wide('catalog-material-samples', 'Construction material samples arranged on a desk'),
  showroom: wide('catalog-showroom', 'Building material showroom with sample panels'),
  steelMill: image('facility-steel-mill', 'Steel coil storage hall with overhead cranes', 900, 672),
  batchingPlant: image('facility-batching-plant', 'Concrete batching plant with cement silos and mixer trucks'),
  glassWorks: image('facility-glass-works', 'Glass panel fabrication hall with storage racks'),
  timberStore: image('facility-timber-store', 'Timber-framed warehouse with stocked shelving'),
  officeCampus: wide('facility-office-campus', 'Modern glazed office building with landscaped grounds'),
  distributionCentre: image('logistics-distribution-centre', 'Distribution centre loading yard with palletised goods'),
  storageYard: image('logistics-storage-yard', 'Outdoor storage yard with steel sections and precast elements'),
  warehouse: wide('logistics-warehouse', 'Large warehouse with pallet racking and forklifts'),
})

export const procurementImageFiles = value => value.widths.map(width => `${value.path}-${width}.webp`)
export const procurementSrcSet = (value, base = '/') => value.widths.map(width => `${base}images/${value.path}-${width}.webp ${width}w`).join(', ')

// Material imagery is chosen from the category and name text. Only categories a photograph actually depicts are
// matched; anything else returns null so callers show a typographic plate instead of a misleading picture.
const materialRules = [
  [/rebar|reinforcement|reinforcing (?:bar|steel)|deformed bar|steel mesh/iu, 'steelRebar'],
  [/steel|\bbeam|girder|joist|\bmetal|hollow section/iu, 'structuralSteel'],
  [/aggregate|gravel|crushed|\bsand\b|ballast/iu, 'aggregates'],
  [/waterproof|membrane|bitumen|damp.?proof/iu, 'waterproofing'],
  [/insulat|mineral wool|rock ?wool/iu, 'insulation'],
  [/masonry|\bblock|brick/iu, 'masonry'],
  [/clad|veneer|\bclt\b|laminated timber|glulam/iu, 'timberCladding'],
  [/timber|wood|lumber|plywood/iu, 'timber'],
  [/glass|glaz|curtain wall|façade|facade/iu, 'glass'],
  [/concrete|cement|ready.?mix|mortar|grout|screed/iu, 'concrete'],
]
export function materialImageKey(...hints) {
  const text = hints.filter(value => typeof value === 'string').join(' ')
  return materialRules.find(([pattern]) => pattern.test(text))?.[1] ?? null
}

// Suppliers have no stored image: each gets a stable illustrative cover chosen from its identifier. The same
// supplier always shows the same cover, it is labelled as illustrative, and it never depicts the supplier itself.
export const supplierCoverKeys = Object.freeze(['steelMill', 'batchingPlant', 'glassWorks', 'timberStore', 'officeCampus', 'distributionCentre'])
export function supplierCover(supplierId) {
  let hash = 7
  for (const character of String(supplierId ?? '')) hash = (hash * 33 + character.codePointAt(0)) >>> 0
  return supplierCoverKeys[hash % supplierCoverKeys.length]
}
