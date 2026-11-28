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

Business DTOs, pagination, idempotency, decimal serialization and state transitions follow each approved feature contract. Use named commands for state-changing APIs.

## Implemented backend authentication — ADR-007

ADR-007 was explicitly approved on 2026-10-24. Its [session contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md) defines the implemented backend `/auth/csrf`, Web `/auth/login`, `/auth/mobile/login`, `/auth/logout` and `/me` routes under `/api/v1`, exact DTO/error semantics, Web cookie/CSRF and Mobile opaque-bearer transport, shared login limits, expiry and committed revocation. These five endpoints appear in Development OpenAPI. No JWT/refresh endpoints are provided. The fallback policy requires authentication for new endpoints unless explicitly anonymous; business endpoint owners must still enforce role AND resource scope. Only server-classified `[SessionActivity]` endpoints renew activity; no current auth/health/polling route does. See [executed API/security evidence](AUTHENTICATION_VERIFICATION.md).

Authentication requires trusted HTTPS and the selected same-origin Web/API arrangement; existing public health HTTP defaults are not approval for credential transport. Client UI/storage dependency choices remain a separately assigned integration step. Credential-bearing requests and auth routes reject HTTP before redirecting; trusted forwarded-header/proxy support is not configured implicitly. Mobile API support does not implement device storage.

## Project Management backend

Issue #22 Step 4 implements the [nine-operation approved Project contract](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md), current-state role/organization/resource authorization, scoped count/item snapshots and Project/member ETag preconditions. All routed Project responses, including early authentication/CSRF failures, use no-store; the nine foreground routes are SessionActivity. Backend, React and Android-first Flutter Project Management are implemented. Step 7.1 audit corrections are implemented with local regression evidence; current-head CI is tracked in [Draft PR #24](https://github.com/BuildPro-Team/BuildPro/pull/24). Independent human review is pending; PR #24 remains Draft, Issue #22 Open, and no merge has been performed. See the [React](PROJECT_MANAGEMENT_REACT.md) and [Flutter](PROJECT_MANAGEMENT_FLUTTER.md) Knowledge Packs. See [backend verification and handoff](PROJECT_MANAGEMENT_BACKEND.md).

## Authentication client integration

Issue #18 implements the React cookie/CSRF and Android-first Flutter bearer clients. Authentication uses trusted same-origin HTTPS Web routing and a configured trusted HTTPS Mobile origin; existing public health HTTP defaults are not credential transports. See the [client Knowledge Pack and evidence](AUTHENTICATION_CLIENTS.md) for state/401/outage/logout semantics, secure storage, strict Vite proxy settings and verification boundaries.


## Quotation comparison and Purchase Orders

The [MVP contract](PURCHASE_ORDER_MVP.md) records the six routes, buyer and supplier projections, comparison ETag, direct issue command and exact decimal strings. These routes use the existing authenticated Web cookie/CSRF and Mobile bearer transport.

## Delivery and Receiving

The [delivery contract](DELIVERY_RECEIVING_MVP.md) records scoped shipment and fulfillment reads, conditional logistics and receipt commands, exact quantity strings and sanitized error responses.

## Messaging

The [Messaging contract](MESSAGING_MVP.md) records current participant and resource authorization, recipient and conversation paging, message history cursors, trusted HTTPS and append-only writes.

## Notifications

The [Notifications contract](NOTIFICATIONS_MVP.md) records the recipient inbox, cursor paging, unread count, mark-read, authorized destination lookups and optional message retry key.
