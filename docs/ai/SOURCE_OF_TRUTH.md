# BuildPro source of truth

This index points to existing authority; it does not replace business documents or approve technical proposals. Initial audit 2026-10-24 at `221cb79f5e929b6937b3f26feac688659ce9cecd`; ADR-007 documentation update based on `fb85d4c91334f6b0d433b6e7870e82be06fd911f`. Authentication design was explicitly approved by the project requester on 2026-10-24; backend implementation and local verification are recorded in [authentication evidence](../implementation/AUTHENTICATION_VERIFICATION.md); human review/CI are separate gates.

## Authority and status

Follow the precedence already stated in the [ADR register §0.2](../architecture/ARCHITECTURE_DECISIONS.md), [security provenance](../architecture/SECURITY_AND_AUTHORIZATION.md) and [UI authority §0](../ui/BUILDPRO_DESIGN_SYSTEM.md):

| Concern | Authority | Interpretation |
| --- | --- | --- |
| Approved business policy | [D01–D06](../design/DECISIONS.md) | Overrides conflicting older Step 2 wording; technical proposals cannot weaken it |
| Scope, actors, use cases | [Scope](../requirements/SCOPE_BASELINE.md), [use cases](../analysis/USE_CASES.md), [roles](../ROLE_PERMISSION_MATRIX.md), [modules](../analysis/MODULES.md), [actor/module matrix](../analysis/ACTOR_MODULE_MATRIX.md) | Requirements, not completed endpoints |
| Entities/fields/relationships | [Domain](../design/DOMAIN_MODEL.md), [relationships](../design/ENTITY_RELATIONSHIPS.md), [ERD](../design/ERD.puml), [dictionary](../design/DATA_DICTIONARY.md), [constraints](../design/DATABASE_RULES_AND_CONSTRAINTS.md) | Thirty-entity logical target; resolve peer conflicts explicitly before affected schema work |
| Project Management contract | [Approved Project contract](../design/PROJECT_MANAGEMENT_CONTRACT.md), [nine-operation API contract](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md) | Requester-approved 2026-10-27 in Issue #22; Domain and guarded PostgreSQL foundation implemented; API/read authorization/clients remain subsequent milestones; evidence in [Knowledge Pack](../implementation/PROJECT_MANAGEMENT_FOUNDATION.md) |
| Material Catalog physical contract | [Material Catalog Database Contract](../design/MATERIAL_CATALOG_DATABASE_CONTRACT.md), [SEC-08](../architecture/SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog) | Approved global ownership, limits, duplicate keys, Unicode normalization, delete/safe-update rules and conflict semantics; Domain, EF/PostgreSQL persistence, GET/POST and conditional PATCH APIs with `xmin`/ETag are implemented, while DELETE remains unimplemented |
| Architecture/security | [Baseline](../architecture/ARCHITECTURE_BASELINE.md), [ADR register](../architecture/ARCHITECTURE_DECISIONS.md), [security](../architecture/SECURITY_AND_AUTHORIZATION.md), [API proposal](../architecture/API_CONTRACT_PLAN.md) | ADR-007 alone ACCEPTED 2026-10-24; other statuses unchanged; backend authentication evidence linked below |
| Authentication technical extension | [Session contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md), [technical schema](../design/AUTHENTICATION_SESSION_SCHEMA.md), [Issue #11 plan](plans/11-authentication.md) | Approved opaque-session direction and one technical table; 30 business entities/164 logical fields unchanged; backend IMPLEMENTED with separate verification evidence |
| Implemented persistence | [Persistence record](../../backend/src/BuildPro.Infrastructure/Persistence/README.md), [DbContext](../../backend/src/BuildPro.Infrastructure/Persistence/BuildProDbContext.cs), [migrations/snapshot](../../backend/src/BuildPro.Infrastructure/Persistence/Migrations) | Eight business entities plus one approved technical session table; not approval of the remaining schema |
| Current transport and development | [API conventions](../implementation/API_CONVENTIONS.md), [README](../../README.md), [foundation history](../implementation/STEP_5_FOUNDATION.md), manifests, code, CI | Code/manifests establish current behavior; historical prose can lag |
| UI | [Design proposal](../ui/BUILDPRO_DESIGN_SYSTEM.md), [token proposal](../ui/buildpro.tokens.json), [Web tokens](../../web/src/styles/tokens.css), [Flutter theme](../../mobile/lib/shared/theme/build_pro_theme.dart) | Reuse implemented values; proposal needs team sign-off; mockups do not grant business authority |

APPROVED means explicitly accepted business scope/policy; PROPOSED awaits review; OPEN is unresolved. IMPLEMENTED means backed by inspected code (and separate test evidence if claimed); NOT IMPLEMENTED means absent from the audited slice. These are two independent axes: an approved requirement may be unimplemented; implemented technology does not silently accept its historical ADR.

## Approved policy checkpoints

Read the detailed guards in D01–D06, not just these mnemonics: D01 approved MR immutability; D02 no-PO RFQ cancellation with transactional allocation release/history preservation; D03 one currency frozen on RFQ issue; D04 server state-machine enforcement with exact vocabulary still OPEN; D05 Site Engineer's single immutable receiving snapshot; D06 invitation/ownership plus conversation/resource authorization. Also preserve same-Project multi-request sourcing through `RFQItemSource` alone and one Supplier per PO. SEC-08 and the Material Catalog Database Contract additionally approve one global shared catalog, P-only management, no MVP deletion, bounded catalog text, category-scoped material-name uniqueness and referenced-record semantic immutability.

## Audited implementation

IMPLEMENTED: layered .NET projects, health/Development DB probe, sanitized errors/CORS/OpenAPI foundation; Organization/User/Role/UserRole entities, configurations, initial migration/snapshot, password-hash service and invariant tests; React shell/module list/API health client; Flutter theme/status/network shell; CI and local PowerShell scripts.

IMPLEMENTED for Issue #11: five authentication endpoints, opaque PostgreSQL sessions, Web CSRF/cookie and Mobile bearer API transports, current-state principal validation, expiry/activity throttling, atomic revocation, bounded login quotas and additive migration. See [acceptance/test evidence](../implementation/AUTHENTICATION_VERIFICATION.md).

IMPLEMENTED for Issue #12 through Milestone 4C: controlled UUIDv7 `MaterialCategory` / `Material` creation and updates, approved Domain validation, EF configurations/DbSets, additive catalog migration and metadata-only `xmin` migration, PostgreSQL checks/FK/indexes and normalized duplicate enforcement. Fresh apply, Authentication-baseline upgrade with preserved Identity/session data, reapply, duplicate/update races, lock ordering and model parity have isolated PostgreSQL 18 evidence. Material Catalog GET/POST and conditional PATCH APIs implement stable reads, strong resource-bound ETags, mandatory `If-Match`, SEC-08 authorization, Web cookie/CSRF and Mobile bearer compatibility, sanitized errors and OpenAPI publication. The fail-closed reference coverage guard currently verifies that no implemented business FK references Material; detectors must be added with future reference entities. DELETE is not implemented.

IMPLEMENTED for Issue #18: React and Android-first Flutter login/restoration/guarded account/logout flows and approved client transports; [client evidence and native CI gates](../implementation/AUTHENTICATION_CLIENTS.md).

IMPLEMENTED for Issue #22 foundation: Project/ProjectMember Domain invariants, creator enrollment, mappings, guarded Manager persistence commands and resource-bound revisions. Project endpoints, scoped resource read services, React/Flutter Project screens and real client Project integration are NOT IMPLEMENTED. See [foundation evidence](../implementation/PROJECT_MANAGEMENT_FOUNDATION.md); Issue remains open.

NOT IMPLEMENTED: Material Catalog DELETE APIs and React/Flutter catalog experiences, other business resource authorization policies, procurement workflows/state machines, persistence for the other 22 business entities, complete business routing/forms and offline synchronization. Refresh-token support is excluded from ADR-007. A module label, folder README, decision approval, security test matrix or mockup is not implementation evidence.

## Conflicts and stale references to preserve visibly

- README and Step 5 history still describe no schema/empty Domain/DbContext; four-entity persistence is merged. Use inspected code and the persistence record for current facts. Do not rewrite historical evidence as newly run tests.
- UC-25's one-request walkthrough is narrower than approved same-Project multi-request sourcing. D01–D06 and the corrected logical design prevail.
- Role/actor matrices' Supplier “View Assigned Projects: Limited” does not grant Project membership/listing; D06 prevails. Administrator commercial access remains OPEN.
- `docs/DECISIONS.md` contains older synchronization TODOs and proposed state candidates; [design decisions](../design/DECISIONS.md) carries the detailed synchronized policies. `DOMAIN_MODEL.md` names missing `STEP_3_APPROVED_DESIGN_DECISIONS.md`; use the existing decision record, do not invent that file.
- The checked-in stack exists although most Step 4 ADRs still say proposed/validation pending. ADR-007 has explicit requester approval recorded separately; do not interpret that as accepting all ADRs or proving runtime behavior. Historical AI readiness/foundation reports retain their audit-time claims; current authentication authority is the contract above.
- Baseline `global.json` requests SDK 10.0.402/latestPatch; installed SDK is 10.0.112. The verified baseline README/CI pin Flutter 3.47.7 with Dart 3.13.5; the original working tree proposes different versions. Seven original working-tree edits address environment/foundation files; those are independent user work and are not imported here.
- UI token metadata says `proposed`; final logo, component library, Flutter navigation, Arabic/RTL and formal visual baseline are unresolved. Stitch/Figma exports are not present as approved repository assets.

When peers disagree without an established override, cite both statements, identify affected acceptance criteria, request the specific business decision and continue unrelated work. Never silently invent a policy, mark an ADR accepted, or rewrite an approved rule to match accidental behavior.
