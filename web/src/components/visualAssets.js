// Local visual asset manifest. Every photograph is served from web/public/images (never hotlinked) and
// was verified as "Free to use under the Unsplash License" on its source page on 2026-12-08.
// Photos are generic illustrative scenes: they never depict a BuildPro customer or one of its Projects.
// Human-readable credits: web/public/images/CREDITS.md (kept in step by brandAssets.test.js).
export const unsplashLicense = 'https://unsplash.com/license'

export const photos = Object.freeze({
  authConstructionSite: {
    path: 'photos/authentication/auth-construction-site', widths: [640, 1120], width: 1120, height: 420,
    alt: 'Construction site with scaffolding, formwork and staged building materials',
    source: 'https://unsplash.com/photos/kO8f82u73Es', creator: 'Jan Huber', creatorUrl: 'https://unsplash.com/@jan_huber',
    use: 'Login and product introduction',
  },
  roleManager: {
    path: 'photos/roles/role-manager-skyline', widths: [800, 1600], width: 1600, height: 400,
    alt: 'Tower cranes over a high-rise under construction at dusk',
    source: 'https://unsplash.com/photos/nhFkTSG1RdE', creator: 'Luan Fonseca', creatorUrl: 'https://unsplash.com/@luanfonsecavisuals',
    use: 'Manager account cover and dashboard banner',
  },
  roleSiteEngineer: {
    path: 'photos/roles/role-site-engineer-plans', widths: [800, 1600], width: 1600, height: 400,
    alt: 'Construction floor plans spread out for review',
    source: 'https://unsplash.com/photos/fNxmdlYHRm8', creator: 'Marina Zvada', creatorUrl: 'https://unsplash.com/@zvada_photo',
    use: 'Site Engineer account cover and dashboard banner',
  },
  roleProcurement: {
    path: 'photos/roles/role-procurement-warehouse', widths: [800, 1600], width: 1600, height: 400,
    alt: 'Building materials stocked on pallet racking in a warehouse',
    source: 'https://unsplash.com/photos/OnbSOhz0oig', creator: 'AFINIS Group', creatorUrl: 'https://unsplash.com/@afinisgroup',
    use: 'Procurement Officer account cover and dashboard banner',
  },
  roleSupplier: {
    path: 'photos/roles/role-supplier-mixer-truck', widths: [800, 1600], width: 1600, height: 400,
    alt: 'Concrete mixer truck arriving at a construction site',
    source: 'https://unsplash.com/photos/PF1daJne7lA', creator: 'CHUTTERSNAP', creatorUrl: 'https://unsplash.com/@chuttersnap',
    use: 'Supplier account cover and dashboard banner',
  },
})

export const photoFormats = ['avif', 'webp']
export const photoFiles = photo => photoFormats.flatMap(format => photo.widths.map(width => `${photo.path}-${width}.${format}`))
export const photoSrcSet = (photo, format, base = '/') => photo.widths.map(width => `${base}images/${photo.path}-${width}.${format} ${width}w`).join(', ')

// Role identity: presentation only. Permissions stay on the server; descriptions name implemented features.
export const roleIdentities = Object.freeze({
  MANAGER: { label: 'Manager', icon: 'briefcase', photo: 'roleManager', tone: 'navy',
    summary: 'Oversee Projects and team access, decide on Material Requests and follow procurement across your organization.' },
  PROCUREMENT_OFFICER: { label: 'Procurement Officer', icon: 'cart', photo: 'roleProcurement', tone: 'orange',
    summary: 'Maintain the material catalog, run RFQs, compare quotations and issue purchase orders.' },
  SITE_ENGINEER: { label: 'Site Engineer', icon: 'hardHat', photo: 'roleSiteEngineer', tone: 'navy',
    summary: 'Follow project Tasks, raise Material Requests and confirm deliveries received on site.' },
  SUPPLIER: { label: 'Supplier', icon: 'warehouse', photo: 'roleSupplier', tone: 'orange',
    summary: 'Respond to RFQ invitations, fulfil purchase orders and dispatch shipments.' },
})
export const roleIdentity = role => roleIdentities[role] ?? null
