# Shared components

Reusable, presentation-focused components belong here. Feature-specific components remain inside their feature folder. Components must use the tokens in `src/styles/tokens.css` and include loading, error, empty, and permission states where relevant.

- `Icon.jsx` — decorative inline SVG icons and the BuildPro brand mark.
- `EmptyState.jsx` — illustrated empty state (local SVGs in `web/public/images/`); pass `as` to keep a heading level and `role="status"` where the empty result should be announced.
- `StatusBadge.jsx` — status pill with a tone from `statusTone.js` (presentation only; backend state machines stay authoritative).
- Data tables use `bp-table`; add `bp-table--stack` with `data-label` cells for row cards on phones, or `bp-scroll-table` for comparison grids that genuinely need horizontal scrolling.
- `Photo.jsx` — local responsive photograph (`<picture>` with AVIF then WebP, explicit size). Register files in `visualAssets.js` and credit them in `web/public/images/CREDITS.md`; `brandAssets.test.js` enforces formats, byte budgets and credits. Use `priority` only for the one above-the-fold image.
- `RoleBanner.jsx` — role identity band (photo, role icon/badge, caller-supplied heading); `RoleIcon` for compact role tiles. Role metadata lives in `visualAssets.js` and is presentation only.
- Lists can use the `bp-record` row pattern (`bp-record__icon` tile) and `bp-timeline` for real lifecycle steps; skeletons (`bp-skeleton`) accompany, never replace, the accessible loading status.
