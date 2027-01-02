# Shared components

Reusable, presentation-focused components belong here. Feature-specific components remain inside their feature folder. Components must use the tokens in `src/styles/tokens.css` and include loading, error, empty, and permission states where relevant.

- `Icon.jsx` — decorative inline SVG icons and the BuildPro brand mark.
- `EmptyState.jsx` — illustrated empty state (local SVGs in `web/public/images/`); pass `as` to keep a heading level and `role="status"` where the empty result should be announced.
- `StatusBadge.jsx` — status pill with a tone from `statusTone.js` (presentation only; backend state machines stay authoritative).
- Data tables use `bp-table`; add `bp-table--stack` with `data-label` cells for row cards on phones, or `bp-scroll-table` for comparison grids that genuinely need horizontal scrolling.
- `Photo.jsx` — local responsive photograph (`<picture>` with AVIF then WebP, explicit size). Register files in `visualAssets.js` and credit them in `web/public/images/CREDITS.md`; `brandAssets.test.js` enforces formats, byte budgets and credits. Use `priority` only for the one above-the-fold image.
- `RoleBanner.jsx` — role identity band (photo, role icon/badge, caller-supplied heading); `RoleIcon` for compact role tiles. Role metadata lives in `visualAssets.js` and is presentation only.
- `Symbol.jsx` — Architectural UI icon: Material Symbols Outlined path data from `materialSymbols.js` as decorative inline SVG (`filled` for the active state; reading-direction icons mirror in RTL). No icon font or CDN.
- `ArchitecturalImage.jsx` — local responsive WebP from `architecturalAssets.js`; `ProjectCover` gives each Project a stable, decorative, explicitly illustrative cover. `architecturalAssets.test.js` enforces formats, sizes, budgets, credits, fonts and the no-CDN rule.
- `BrandTile.jsx` — sidebar (`RailMark`) and sign-in (`GoldMark`) brand tiles.
- Pages place their primary action in the shell top bar with `TopbarActions` (`src/layouts/PageChrome.jsx`) and may set the breadcrumb with `usePageTrail` (`src/layouts/pageChromeContext.js`); the page keeps the permission check and handler.
- Lists can use the `bp-record` row pattern (`bp-record__icon` tile) and `bp-timeline` for real lifecycle steps; skeletons (`bp-skeleton`) accompany, never replace, the accessible loading status.
