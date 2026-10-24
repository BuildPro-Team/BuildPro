---
name: react-frontend-development
description: "Build or update approved BuildPro React pages, components and API interactions using existing feature folders, reusable components and token conventions."
---

# React Frontend Development

## Trigger and preconditions

Approved screen/use case, actual API contract, Web scope instructions and shared route/component ownership; UI baseline remains proposed. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [React conventions](../../../web/AGENTS.md)
- [Reuse boundary](../../../web/src/components/README.md)
- [Implemented tokens](../../../web/src/styles/tokens.css)
- [Visual proposal](../../../docs/ui/BUILDPRO_DESIGN_SYSTEM.md)
- [API integration](../../../web/src/services/apiClient.js)
- [Actual dependencies/checks](../../../web/package.json)

## Workflow

1. Inspect current app/layout/feature patterns and API helpers. Reuse components/tokens before adding variants; coordinate App/navigation, shared components and styles with the other feature owner.
2. Build cohesive function components/hooks, validated accessible forms and cancellable API calls. No routing/form/state library is currently established; propose additions only for a concrete approved need.
3. Handle pending, server/field errors, empty and denied states; prevent stale effects and duplicate submissions. Match approved session transport when available, never implement client-only permission enforcement.
4. Verify keyboard/focus/labels, responsive layouts and API failure handling. Add behavior/regression coverage appropriate to the interaction and run npm run check.

## Verification

Use actual API contracts, Node tests/Oxlint/Vite checks and representative viewport/manual evidence. State lack of rendered-component/browser coverage when applicable.

## Deliverables

Reusable React changes with responsive/accessible states, tests and screenshots when available/relevant.

## Safety boundaries

Do not invent branding, business fields, auth storage or approved mocks; no secrets in VITE variables, no direct database access or unapproved dependencies.
