# Material Requests (Issue #34)

Material Request list, draft editing and submit for Android. Requests are Project-scoped.

- Routes: `/projects/{projectId}/material-requests` (list, status filter, paging, create draft) and `/material-requests/{requestId}` (detail, required date, Catalog item picker, item edit and remove, submit).
- Every call uses `AuthController.request` with the bearer held by the auth owner. This feature stores no token.
- Quantities are always exact strings that match the server grammar. They are never converted to `double`.
- Every write after creation sends the request's strong `mr-v1` ETag as `If-Match`. On 409/412/428 the screen refreshes in the background and keeps the draft text in its controllers.
- Site Engineers can edit their own requests while they are `DRAFT` or `MODIFICATION_REQUESTED`. Managers and Procurement Officers in scope have read-only access. The server re-checks every rule.
- Not included: approval decisions (#35), Task linkage (#23) and priority.

Technical decisions are PROPOSED pending independent review. See `docs/design/MATERIAL_REQUEST_CONTRACT.md` §11.
