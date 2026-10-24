---
name: flutter-mobile-development
description: "Build or update approved BuildPro Flutter features for Android using shared backend contracts, existing routing/theme/network conventions and mobile interaction patterns."
---

# Flutter Mobile Development

## Trigger and preconditions

Approved mobile use case/API contract, Flutter scope instructions, SDK/dependency availability and shared navigation/theme ownership. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Mobile rules](../../../mobile/AGENTS.md)
- [Dependencies](../../../mobile/pubspec.yaml)
- [Navigation baseline](../../../mobile/lib/core/routing/app_routes.dart)
- [Theme](../../../mobile/lib/shared/theme/build_pro_theme.dart)
- [Network abstraction](../../../mobile/lib/core/network/health_service.dart)
- [Proposed mobile guidance](../../../docs/ui/BUILDPRO_DESIGN_SYSTEM.md)

## Workflow

1. Inspect existing app/core/feature/shared code and agree API/session/navigation dependencies. Adapt workflows to touch, narrow viewports and Android keyboard/back behavior.
2. Reuse theme/widgets and injectable services; align form fields/validation and permission outcomes with backend and Web, not a copied desktop layout.
3. Implement loading/error/empty/denied states, timeouts/retry and lifecycle disposal. Do not invent offline writes or persist ordinary-preference credentials; use the future approved session/secure storage design.
4. Add unit/widget regression coverage and run flutter analyze/flutter test when the toolchain is usable; record device/emulator checks separately.

## Verification

Verify disposal/mounted behavior, network failure and navigation/forms with meaningful tests; report SDK/cache/package blockers accurately.

## Deliverables

Android-adapted Flutter changes/tests, API compatibility notes and actual verification evidence.

## Safety boundaries

No embedded secrets, unapproved offline sync/session design, extra backend entities, global SDK modification or iOS delivery claim without evidence.
