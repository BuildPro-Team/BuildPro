# BuildPro Web visual assets

All assets are stored locally and served from `/images/`; nothing is hotlinked at runtime.
Machine-readable metadata (paths, sizes, alt text) lives in `web/src/components/visualAssets.js`;
`web/src/components/brandAssets.test.js` keeps this file, the manifest and the files on disk in step.

Photographs are generic, illustrative construction scenes. They do not depict BuildPro customers,
their organizations or their Projects.

## Photographs (Unsplash License)

License: <https://unsplash.com/license>. Each photo page was checked on 2026-12-08 and showed
"Free to use under the Unsplash License" (not Unsplash+). Attribution is optional but given here.
The license forbids selling unmodified copies and compiling Unsplash images into a competing service;
it does not cover trademarks or recognizable people, so crops were chosen to exclude legible brand
signage and licence plates, and no face is identifiable.

Derivatives were cropped and encoded by the Unsplash image CDN (`rect`, `w`, `h`, `fm`, `q` parameters)
as AVIF (primary) and WebP (fallback), each at two widths. Download date: 2026-12-08.
The Site Engineer and Procurement Officer photos were added on 2026-12-08 under the same license checks;
the warehouse crop excludes the forklift maker's name. The login photo also has a mild tone adjustment (`bri=8&con=12&vib=15`) so it reads clearly beside the UI.

| File stem (`photos/…`) | Widths | Ratio | Used in | Source | Creator | Alt text |
|---|---|---|---|---|---|---|
| `authentication/auth-construction-site` | 640, 1120 | 8:3 | Login and product introduction | <https://unsplash.com/photos/kO8f82u73Es> | Jan Huber | Construction site with scaffolding, formwork and staged building materials |
| `roles/role-manager-skyline` | 800, 1600 | 4:1 | Manager account cover and dashboard banner | <https://unsplash.com/photos/nhFkTSG1RdE> | Luan Fonseca | Tower cranes over a high-rise under construction at dusk |
| `roles/role-site-engineer-plans` | 800, 1600 | 4:1 | Site Engineer account cover and dashboard banner | <https://unsplash.com/photos/fNxmdlYHRm8> | Marina Zvada | Construction floor plans spread out for review |
| `roles/role-procurement-warehouse` | 800, 1600 | 4:1 | Procurement Officer account cover and dashboard banner | <https://unsplash.com/photos/OnbSOhz0oig> | AFINIS Group | Building materials stocked on pallet racking in a warehouse |
| `roles/role-supplier-mixer-truck` | 800, 1600 | 4:1 | Supplier account cover and dashboard banner | <https://unsplash.com/photos/PF1daJne7lA> | CHUTTERSNAP | Concrete mixer truck arriving at a construction site |

Role covers and banners are decorative (empty `alt`) because the adjacent heading and badge name the role; the alt text
above documents the content and is used where the photo is informative (login).

## Illustrations and icons (original)

| File | Used in | Origin |
|---|---|---|
| `favicon.svg` | Browser tab / app icon | Original, from the existing BuildPro brand mark |
| `empty-records.svg`, `empty-search.svg`, `empty-inbox.svg`, `empty-delivery.svg` | Shared `EmptyState` | Original SVG artwork in the BuildPro palette |

Interface icons are inline SVG in `web/src/components/Icon.jsx`. The role, workflow and feedback glyphs
follow Lucide outlines (<https://lucide.dev>, ISC License); no icon package is installed.

## Material Symbols Outlined

The reference library in web/src/components/materialSymbols.js contains 44 outlined symbols with outline and filled paths. BuildPro extracted the path data from Google SVGs into a local JavaScript module. Both variants were checked against [Google's Material Design Icons repository](https://github.com/google/material-design-icons/tree/10ecc14790612ca8fd164e3f4ffe9c16fc50d5b7) or its official SVG host.

[Apache License 2.0](licenses/material-symbols-APACHE-2.0.txt) applies to the Material Symbols path data. The active BuildPro icon components keep their existing artwork.
## Google Stitch-generated UI imagery

This directory contains 50 illustrative WebP design assets created for the BuildPro UI:
10 architectural images and 40 procurement/supplier images. These are design illustrations,
not photographs or claims about real customers, suppliers, facilities, inventory, or projects.

The project owner requested including these illustrations in the public BuildPro repository on 2027-01-02. This records the repository publication request only; it does not certify that all third-party rights or service-specific export terms have been independently verified. Rights and applicable terms remain pending review.
The image inventory and SHA-256 values are recorded in
docs/ui/proposals/images.csv.
