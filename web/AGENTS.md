# Web scope

- React 19 + JavaScript + Vite 8 with npm lockfile, Oxlint and Node's test runner. Use existing function components/hooks and `src/features/<module>`, `src/components`, `src/layouts`, `src/services`, `src/styles` boundaries.
- Reuse [shared component guidance](src/components/README.md), [tokens](src/styles/tokens.css) and `src/styles/global.css`; review the [proposed UI specification](../docs/ui/BUILDPRO_DESIGN_SYSTEM.md) without calling it approved. Coordinate changes to tokens, layout and common components.
- `src/app/App.jsx` resolves through the authentication gate to a guarded account landing; no routing library or procurement routes are installed. Coordinate route additions with the other developer. Do not invent router/form/state frameworks merely to fill scaffold folders.
- Centralize HTTP in `src/services`, using `apiClient.js` configuration and cancellation patterns; handle non-success responses and sanitized API errors. UI role hints cannot grant server permissions. ADR-007 Web authentication uses same-origin HTTPS cookies and explicit CSRF; JavaScript never reads/stores the session secret. See [client lifecycle/evidence](../docs/implementation/AUTHENTICATION_CLIENTS.md).
- Feature forms need accessible labels, client feedback consistent with server validation, pending/duplicate-submit handling, retained input on failure, and field/general errors. Use native controls before custom controls.
- Show loading, error/retry, empty and denied states as applicable. Dispose effects/cancel stale requests; do not let stale responses overwrite current state.
- Test narrow/mobile layouts and keyboard/focus behavior; use semantic landmarks, associated labels and non-color-only feedback. Flutter has its own layout, with shared API meaning.
- Run `npm run check` inside `web` after dependencies are available. Existing tests cover the API client, not full rendered UI; add meaningful behavior coverage for changed interactions using the approved testing approach.
- Use [react-frontend-development](../.agents/skills/react-frontend-development/SKILL.md) and [UI review](../.agents/skills/ui-ux-consistency-review/SKILL.md) for relevant changes.
