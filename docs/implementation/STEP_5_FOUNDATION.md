# BuildPro Step 5 Project Foundation

## Scope

This document records the project foundation that exists before database and business-feature implementation. The foundation provides one backend, one web client, and one Android-first mobile client in a shared repository. It does not implement procurement workflows or a database schema.

## Project structure

```text
backend/
  BuildPro.slnx
  src/
    BuildPro.Api/             ASP.NET Core presentation and composition root
    BuildPro.Application/     Application boundary and approved module catalog
    BuildPro.Domain/          Domain assembly without business entities
    BuildPro.Infrastructure/  EF Core/Npgsql registration and connectivity foundation
  tests/
    BuildPro.UnitTests/
    BuildPro.IntegrationTests/

web/
  public/
  src/
    app/
    components/
    features/
    hooks/
    layouts/
    services/
    styles/

mobile/
  android/
  lib/
    app/
    core/
    features/status/
    shared/
  test/

docs/                     Requirements, analysis, architecture, design, UI, and implementation records
scripts/                  Local setup, run, health, and verification scripts
.github/workflows/        Continuous-integration workflow
```

The backend dependency direction is:

- `BuildPro.Api` references `BuildPro.Application` and `BuildPro.Infrastructure`.
- `BuildPro.Infrastructure` references `BuildPro.Application` and `BuildPro.Domain`.
- `BuildPro.Application` references `BuildPro.Domain`.
- `BuildPro.Domain` has no project dependency.

The web and mobile clients call the same versioned backend API. Neither client connects directly to PostgreSQL.

## Confirmed technology stack

| Area | Technology |
|---|---|
| Backend | C#, ASP.NET Core Web API, .NET 10 (`net10.0`) |
| Architecture | Modular monolith with layered projects |
| API | REST/JSON under `/api/v1`; development OpenAPI support |
| Persistence foundation | Entity Framework Core 10.0.13 and Npgsql EF Core provider 10.0.0 |
| Database target | PostgreSQL 18 |
| Web | React 19, JavaScript, Vite 8 |
| Mobile | Flutter 3.47.7, Dart 3.13.5, Android-first |
| Tests | xUnit, Node test runner, Flutter test |
| Automation | GitHub Actions |

## Implemented foundation

- ASP.NET Core startup, configuration, dependency injection, OpenAPI registration, development CORS, and sanitized global exception handling.
- General API health endpoint and a development-only database-connectivity probe.
- Empty `BuildProDbContext` foundation with no entity mappings or automatic schema operations.
- React application shell, approved-module catalog display, and shared API health client.
- Flutter application shell, Android project, shared API configuration, and status screen.
- Backend unit and integration tests, web API-client tests, and Flutter widget tests.
- Local setup, run, health-check, and verification scripts.

## Recorded build and test results

The following results were executed locally in this workspace on 2026-10-16 before this document was added. They were not rerun merely to create this documentation.

| Component | Executed check | Result |
|---|---|---|
| Backend | `dotnet restore backend/BuildPro.slnx` | PASS |
| Backend | Release build of `backend/BuildPro.slnx` | PASS — 0 warnings, 0 errors |
| Backend | Unit tests | PASS — 1 passed, 0 failed, 0 skipped |
| Backend | Integration tests | PASS — 1 passed, 0 failed, 0 skipped |
| Web | Production build | PASS |
| Web | Existing Node tests | PASS — 2 passed, 0 failed |
| Mobile | `flutter pub get` | PASS |
| Mobile | `flutter analyze` | PASS — no issues reported |
| Mobile | `flutter test` | PASS |

No external browser session, physical Android device run, deployed environment, or live PostgreSQL connectivity check is claimed by this record. The integration test hosts the API in the test process; it is not evidence of a deployed runtime environment.

## Local PostgreSQL configuration

The local development configuration identifies:

- PostgreSQL version: 18
- Host: `127.0.0.1`
- Port: `5433`
- Database: `buildpro_dev`
- Connection-string key: `ConnectionStrings:BuildPro`

No database username or password is stored in the repository. Developers supply the complete connection string through .NET User Secrets or another local environment-specific configuration source. The API can start without a database connection string; in that state, the development database probe reports that the database is unconfigured.

No PostgreSQL data was created, altered, or deleted during foundation verification.

## Deferred implementation

The following work remains outside the project-foundation scope:

- Domain entities, aggregate behavior, and procurement business rules.
- EF Core entity mappings, migrations, database tables, constraints, and seed data.
- Authentication, authorization enforcement, and session lifecycle behavior.
- Material requests, approvals, RFQs, quotations, awards, purchase orders, deliveries, receiving, messaging, notifications, dashboards, and reporting workflows.
- Final state-transition rules, error contracts, concurrency and idempotency behavior, money and quantity precision, and other decisions already identified in the architecture documents.
- Hosted deployment and production PostgreSQL configuration.

The approved requirements, architecture, database design, and UI documentation remain the authority for subsequent implementation phases.
