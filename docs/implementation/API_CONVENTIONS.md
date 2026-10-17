# BuildPro API Conventions

## Current foundation contract

- Base path: `/api/v1`.
- Representation: UTF-8 JSON with ASP.NET Core camel-case serialization.
- General health: `GET /api/v1/health`; public and independent of database configuration.
- Development database probe: `GET /api/v1/health/database`; hidden from OpenAPI and returns `404` outside Development.
- OpenAPI document in Development: `/openapi/v1.json`.
- Unexpected server errors use sanitized RFC 7807 problem details with a request identifier.
- Browser CORS is allowlisted from configuration. The initial development origin is `http://localhost:5173`.

## Client configuration

- Web reads `VITE_API_BASE_URL` and defaults to `http://localhost:5090` for local development.
- Flutter reads `API_BASE_URL` from `--dart-define` and defaults to `http://10.0.2.2:5090` for the Android Emulator.
- Neither client contains database credentials or connects directly to PostgreSQL.

## Deferred contract decisions

Business endpoints, authentication/session transport, exact errors, pagination, idempotency, decimal serialization, and state-transition vocabularies remain unimplemented until the existing architecture blockers are resolved. New status-changing APIs must be named commands, not arbitrary status patches.
