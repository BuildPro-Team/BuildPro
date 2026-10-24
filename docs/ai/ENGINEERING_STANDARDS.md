# Engineering standards and verification

This fills operational gaps in the existing architecture, API, UI and persistence documentation; the [authority index](SOURCE_OF_TRUTH.md) remains the entry point.

## Engineering rules

- Architecture: inward dependencies, isolated Domain, Application orchestration, Infrastructure adapters/mappings and thin HTTP presentation. Logical module contracts prevent accidental cross-module coupling; clients have no database access.
- Quality: `.editorconfig`, existing language naming, cohesive functions/components, reusable shared units, explicit errors/cancellation and no speculative frameworks/optimization. Preserve established Identity rules.
- Data: PK/FK/check/unique constraints, explicit nullability/index purpose, transaction boundaries and concurrency tests for contended invariants. Review tenant ownership through the actual relationship chain. Never assume an organization column or EF global filter alone proves isolation.
- Security: least privilege and server-side role AND tenant/resource checks; opaque cross-resource errors; sanitized logs; server-derived actor/scope; no mass assignment or secret logging. The documented security matrix is test requirements, not completed protections.
- UI: reuse existing tokens/theme/components while the visual specification remains proposed. Coordinate navigation and field/API validation, accessible semantics/focus and loading/error/empty/denied states. Both clients share business meaning and permission outcomes.
- Tests: unit coverage for domain/service boundaries, real PostgreSQL integration for persistence/constraints/concurrency and server authorization tests for protected operations. Add regression cases that would fail before the fix. CI and human review are separate gates; documentation-only changes need configuration checks, not a database.

## Commands (repository root unless stated)

| Area | Commands | Preconditions / evidence boundary |
| --- | --- | --- |
| AI setup | `node scripts/validate-ai-setup.mjs`; `node --test scripts/validate-ai-setup.test.mjs`; `git diff --check` | Node 24; no packages, PostgreSQL or external access |
| Backend | `dotnet restore backend/BuildPro.slnx`; `dotnet build backend/BuildPro.slnx -c Release --no-restore`; `dotnet test backend/BuildPro.slnx -c Release --no-build` | SDK compatible with global.json; NuGet access/cache; inspect database variables before test execution |
| Web | In `web`: `npm ci`; `npm run check` | Node 24, lockfile and package cache/network. `check` = lint + Node tests + Vite build |
| Mobile | In `mobile`: `flutter pub get`; `flutter analyze`; `flutter test` | Approved Flutter/Dart versions, writable SDK cache and dependencies; physical-device evidence separate |
| Existing aggregate | `pwsh -File scripts/verify.ps1` | PowerShell plus all toolchains; inspect test variables first; not available on this audited host |
| EF tools | `dotnet tool restore` | Restore local manifest; do not install a different global tool |
| Model parity | `dotnet ef migrations has-pending-model-changes --project backend/src/BuildPro.Infrastructure --startup-project backend/src/BuildPro.Api --configuration Release --no-build` | Factory needs explicitly configured isolated `BUILDPRO_MIGRATIONS_CONNECTION_STRING`; never use development configuration |

For database checks read the [persistence record](../../backend/src/BuildPro.Infrastructure/Persistence/README.md) and [migration skill](../../.agents/skills/ef-core-migration-safety/SKILL.md) first. `BUILDPRO_TEST_CONNECTION_STRING` and `BUILDPRO_MIGRATIONS_CONNECTION_STRING` must target owned disposable `buildpro_test_*` PostgreSQL 18 databases. Test setup applies migrations and ResetAsync truncates Identity tables. Verify configuration without displaying values; never inherit an unknown test target. No database checks were run for this configuration-only setup.

Report command, directory, result/exit code, test counts/skips when available and blockers. Absence of the test variable skips PostgreSQL tests; an overall green test command with skips does not prove persistence. A blocked SDK/package restore is not a test failure or a pass. Do not change SDK pins or global tools merely to make AI setup checks green.

## Validator boundary

The zero-dependency validator checks the managed AI files, local Markdown paths, constrained skill metadata, duplicate names, GitHub form/workflow shape and narrow unsafe-instruction/credential patterns. It does not parse all Markdown syntax, validate external URLs/fragments, prove semantic consistency/security, scan the full repository/history, or simulate a real GitHub runner. GitHub `.yml` files added by this setup deliberately use JSON serialization, a YAML-compatible subset, so Node can validate syntax/structure without another dependency. Keep those managed files in that subset or deliberately update the validator/parser together.
