# Delivery and Receiving MVP

[Issue #40](https://github.com/BuildPro-Team/BuildPro/issues/40) adds supplier shipments and confirmed site receipts to issued Purchase Orders in ASP.NET Core, PostgreSQL, React and Flutter. The [approved plan](../ai/plans/40-delivery-receiving.md) records the lifecycle, authorization and reconciliation decisions.

## REST contract

Routes use `/api/v1`, trusted HTTPS, Web cookie/CSRF or Mobile bearer authentication and `Cache-Control: no-store`. Buyer views are scoped to Managers in the owning organization and assigned Procurement Officers and Site Engineers. The Supplier routes require an active Supplier user in the owning active Supplier organization. Shipment commands use the current strong ETag in `If-Match`.

| Operation | Representation or command |
| --- | --- |
| `GET /deliveries`, `GET /supplier/deliveries` | Scoped paged list with `page` and `pageSize`, default 1 and 25 and maximum size 100. |
| `GET /deliveries/{deliveryId}`, `GET /supplier/deliveries/{deliveryId}` | Versioned shipment, lines, receipt progress, order totals and current capabilities. |
| `GET /purchase-orders/{orderId}/deliveries`, `GET /supplier/purchase-orders/{orderId}/deliveries` | Versioned fulfillment totals and shipment list. |
| `POST /supplier/purchase-orders/{orderId}/deliveries` | Takes `expectedDeliveryDate` and nonempty `items` with `purchaseOrderItemId` and `shippedQuantity`. Uses the supplier fulfillment ETag. Returns `201`, Location and the new shipment with its ETag. |
| `PUT /supplier/deliveries/{deliveryId}/expected-date` | Sets or clears `expectedDeliveryDate` in `PREPARING`. |
| `POST /supplier/deliveries/{deliveryId}/dispatch`, `POST /supplier/deliveries/{deliveryId}/deliver` | Bodyless commands that record dispatch or arrival with server UTC timestamps. |
| `POST /deliveries/{deliveryId}/items/{itemId}/receive` | Accepts `receivedQuantity`, `acceptedQuantity` and optional `discrepancies` entries with `type`, `affectedQuantity` and optional `description`. Confirms one line using its buyer shipment ETag. |

The expected date is a calendar date or null. Quantities are exact decimal strings with up to 15 whole and three fractional digits. Shipment and discrepancy quantities are strictly positive. Actual and accepted amounts can be zero. The four manually reportable discrepancy types are `DAMAGED`, `INCORRECT`, `QUALITY` and `REJECTED`. Descriptions are optional and limited to 2,000 characters. The server adds `SHORTAGE` or `EXCESS` automatically.

Common problems use `401` for invalid sessions, `403` for role denial, opaque `404` for unscoped records, `409` for state, repeated confirmation or capacity conflict, `412` for stale versions, `422` for invalid or unreconciled quantities and `428` for missing `If-Match`.

## Defense Knowledge Pack

### 1. How do partial shipments work?

Suppliers create one or more `PREPARING` shipments with fixed PO lines. They can update the expected date while preparing, then dispatch and mark arrival. New shipments require an active Project. Existing logistics and receiving can finish on a completed Project. Receipt progress comes from confirmed lines.

### 2. What do remaining and available mean?

Remaining is ordered minus confirmed accepted. Positive remaining quantity on any issued PO item blocks Project completion under [F67-01](../design/PROJECT_MANAGEMENT_CONTRACT.md#completion-eligibility). Available to ship also subtracts declared shipment quantities that are still awaiting confirmation, including preparing shipments. Shipped totals include dispatched and delivered shipments, including replacements. Cumulative shipped can exceed the original order after a rejected or short shipment has freed capacity.

### 3. How are physical excess and unaccepted quantities recorded?

For four ordered, three shipped, 3.500 physically received and two accepted, the full 3.500 is stored and an excess of 0.500 is recorded. The engineer must explain the remaining 1.000 within the shipment with a manual discrepancy, for example damage. Two units remain to fulfill. A shortage is computed separately when actual receipt is below the shipped quantity. The PO ordered quantity stays four.

### 4. What makes a receipt immutable during concurrency?

Shipment and receipt commands take a shared Project row lock before the exclusive parent PO row lock, recheck authorization and load the latest revision and balances. The shared Project lock serializes receipt confirmation with Project completion. A receipt saves actual, accepted, receiver and UTC time with its discrepancies in one transaction. A competing request gets a stale-version or already-received response. The additive migration refuses rollback while any delivery history is retained.

### 5. Who can see or change fulfillment data?

The owning Supplier manages its own logistics and sees shipment quantities and discrepancy types and amounts. The assigned Site Engineer alone confirms receipt. Assigned Procurement Officers and owning-organization Managers monitor. Buyer views receive the receiver and discrepancy descriptions. A Site Engineer can use the fulfillment view without access to commercial price data.

## Verification

| Check | Result |
| --- | --- |
| .NET Release build and unit tests | Passed with zero build warnings or errors. All 250 unit tests passed. |
| Focused API and PostgreSQL | All 29 tests passed with zero skips. The suite covers authorization, reconciliation, OpenAPI and concurrent shipment and receipt requests. |
| PostgreSQL 18 migrations | Fresh migration and schema checks passed. A separate populated purchase-order upgrade passed with reapplication, model parity and refusal to remove retained history. |
| React | Lint, 13 Node test files and production build passed. Lint reported two existing React warnings. Three focused Playwright tests passed. |
| Real HTTPS Web | Firefox verified the production React build through trusted HTTPS to ASP.NET Core and PostgreSQL 18. The workflow issued a PO, created and delivered a partial shipment, confirmed a site receipt with excess and damage, checked replacement capacity and verified monitoring and supplier confidentiality. |
| Flutter | Analysis passed. Eight delivery and PO widget tests passed. |
| Native Android HTTPS | Pending. The device check found no connected Android target. |

Independent human review and exact-head GitHub Actions are separate acceptance gates.
