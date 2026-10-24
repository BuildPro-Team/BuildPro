---
name: api-contract-review
description: "Review new or changed BuildPro REST endpoints and DTOs for validation, errors, versioning and compatibility with both Web and Mobile clients."
---

# Api Contract Review

## Trigger and preconditions

Endpoint/DTO/client diff, use case and current generated/declared contract; identify unavailable auth or pagination decisions. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Implemented transport](../../../docs/implementation/API_CONVENTIONS.md)
- [Proposed business API](../../../docs/architecture/API_CONTRACT_PLAN.md)
- [Resource authorization](../../../docs/architecture/SECURITY_AND_AUTHORIZATION.md)
- [Current Web consumer](../../../web/src/services/apiClient.js)
- [Current Mobile consumer](../../../mobile/lib/core/network/health_service.dart)

## Workflow

1. Compare routes/methods under /api/v1, explicit DTOs and required/null/decimal/date fields against the use case; avoid binding persistence entities or client-controlled actor/scope.
2. Review authentication, resource authorization, request validation, status commands, bounded pagination/filter/sort, sanitized errors and non-success behavior. Mark undecided error/idempotency conventions instead of inventing approval.
3. Check OpenAPI and both clients for breaking changes, serialization/currency consistency and loading/retry/validation interpretation. Require compatibility or an explicit coordinated transition.

## Verification

Trace request/response and denial cases through API tests and client contracts; generated OpenAPI availability is not endpoint implementation proof.

## Deliverables

Read-only contract findings, compatibility matrix, missing decisions/tests and integration recommendation.

## Safety boundaries

Do not add endpoints, publish OpenAPI, choose unresolved session transport or expose tenant/commercial data as part of review.
