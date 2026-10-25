# Mobile scope

- Flutter/Dart, Android-first. Inspect `pubspec.yaml`, lockfile and CI's Flutter pin before running checks; keep `lib/app`, `lib/core`, `lib/features/<feature>` and `lib/shared` responsibilities.
- Build around existing widgets, `shared/theme/build_pro_theme.dart`, network/error abstractions and constructor injection. Avoid introducing a state/navigation framework without a concrete approved need.
- Extend `core/routing/app_routes.dart` and app navigation coherently; coordinate shared route/theme edits. Home/login and other named entries resolve through the same auth gate; no procurement navigation is implemented. Use mobile interaction patterns rather than desktop tables/sidebar copies.
- Use the shared `/api/v1` contracts through network services; configure `API_BASE_URL` using dart-define. Android Emulator uses `10.0.2.2`; actual devices need an authorized LAN endpoint. Cleartext is debug-only; shared/release traffic uses HTTPS.
- Forms need field validation aligned with server rules, accessible labels, keyboard handling, retained input and pending/error/retry states. Close owned clients/controllers; avoid state updates after disposal.
- Offline writes, queued procurement commands and synchronization are not approved. Display connection failures and allow safe retry without inventing offline success or duplicate writes.
- Authentication follows approved ADR-007: strict HTTPS native bearer requests and origin-bound Android secure storage. See [client lifecycle/evidence](../docs/implementation/AUTHENTICATION_CLIENTS.md). Never embed secrets, invent refresh/session tables, or persist credentials in ordinary preferences/logs.
- Add unit/widget tests for changed behavior, denied/error/loading states and lifecycle safety. Run `flutter analyze` and `flutter test`; device verification is separate evidence from widget tests.
- Use [flutter-mobile-development](../.agents/skills/flutter-mobile-development/SKILL.md) and the [proposed UI guidance](../docs/ui/BUILDPRO_DESIGN_SYSTEM.md).
