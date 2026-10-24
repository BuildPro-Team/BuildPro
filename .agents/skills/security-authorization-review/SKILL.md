---
name: security-authorization-review
description: "Review changed BuildPro authentication, permissions, resource queries, tenant boundaries or sensitive-data handling for concrete vulnerabilities and missing negative tests."
---

# Security Authorization Review

## Trigger and preconditions

Threat/use-case context, code/diff, principal/session decisions and expected permissions; inspect actual implemented protections. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Threat scenarios, SEC blockers and acceptance requirements](../../../docs/architecture/SECURITY_AND_AUTHORIZATION.md)
- [D06 and state/integrity guards](../../../docs/design/DECISIONS.md)
- [Role intent](../../../docs/ROLE_PERMISSION_MATRIX.md)
- [Existing Identity invariants](../../../backend/src/BuildPro.Infrastructure/Persistence/README.md)

## Workflow

1. Trace anonymous/authenticated requests through active account/session validation, server roles, organization/Project/resource/Supplier ownership and query/projection boundaries.
2. Attempt reasoning about IDOR, role escalation, cross-tenant list/search/count leaks, spoofed actor/supplier IDs, mass assignment, conversation participation and state/receipt races. Use safe test fixtures rather than live attacks.
3. Review password/hash/session transport/storage/CSRF/revocation assumptions, input handling, secrets and sanitized logs/errors. Null organization or admin role never grants tenant commercial access by default.
4. Distinguish current code from documented future controls; list unresolved SEC/ADR choices and require positive/negative authorization evidence for changed operations.

## Verification

Inspect/execute only safe authorized tests. Tests need multiple buyer/Supplier organizations and unauthorized resources; expected security matrices are not executed evidence.

## Deliverables

Read-only severity/path/line findings with exploit scenario, mitigation and regression tests; explicit implemented versus required controls.

## Safety boundaries

No live exploitation, credential output, permission weakening or invented session/admin/catalog policy. Do not implement refresh/session/audit storage without model approval.
