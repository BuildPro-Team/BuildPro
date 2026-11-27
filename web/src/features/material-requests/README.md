# Material Request Management (Issue #34)

Project-scoped draft composition, submission and read views over the auth-owned cookie/CSRF transport.

- Routes: `/projects/{projectId}/material-requests` (list, status filter, create draft) and `/material-requests/{requestId}` (detail, required date, items, submit).
- Site Engineers who created a request may edit it while it is `DRAFT` or `MODIFICATION_REQUESTED`. Managers and Procurement Officers in scope have read-only access. The server re-checks every write.
- Quantities stay as exact strings (`^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$`, greater than 0). They are never parsed as floating-point numbers.
- Every write after creation sends the request's strong `mr-v1` ETag as `If-Match`. On 409/412/428 the page refreshes in the background and keeps unsaved input.
- Not included: approval decisions (#35), Task linkage (#23), priority, and automatic Task copying.

The technical decisions behind this are PROPOSED pending independent technical review. See `docs/design/MATERIAL_REQUEST_CONTRACT.md` §11.
