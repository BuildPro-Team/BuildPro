# Quotation Comparison and Purchase Orders MVP

[Issues #38](https://github.com/BuildPro-Team/BuildPro/issues/38) and [#39](https://github.com/BuildPro-Team/BuildPro/issues/39) deliver buyer comparison, direct PO issuance and buyer/supplier order views in ASP.NET Core, PostgreSQL, React and Flutter. The [approved decisions](../ai/plans/38-39-purchase-orders.md) record the fixed [PR #59](https://github.com/BuildPro-Team/BuildPro/pull/59) starting point and policy.

## HTTP contract

Every route uses `/api/v1`, trusted HTTPS, cookie/CSRF for Web writes or bearer authentication for Flutter, and `Cache-Control: no-store`. Buyer reads require an active Manager in the owning organization or an active Procurement Officer assigned to the Project. Issuing requires the Procurement Officer and an active Project. Supplier reads require an active user with the Supplier role in the order's active Supplier organization.

| Route | Response |
| --- | --- |
| `GET /rfqs/{rfqId}/quotation-comparison` | `200` with `rfqId`, `title`, `rfqStatus`, `currencyCode`, `submissionDeadline`, `canIssue`, `demand` and eligible `offers`. The strong ETag represents the current terms and remaining demand. Cancelled RFQs return an empty comparison. |
| `POST /rfqs/{rfqId}/purchase-orders` | Accepts `quotationId` and an array of `items` containing `quotationItemId` and string `orderedQuantity`. Requires a strong comparison `If-Match`. Returns `201`, `Location` and the issued order. |
| `GET /purchase-orders`, `GET /purchase-orders/{orderId}` | Scoped buyer list and detail. |
| `GET /supplier/purchase-orders`, `GET /supplier/purchase-orders/{orderId}` | Own issued order list and detail. |

List routes use `page` and `pageSize` with defaults of 1 and 25 and a maximum page size of 100. Detail includes `order`, `items`, `total` and `paymentTerms`. Requested, offered and ordered quantities and unit prices are decimal strings. Order amounts are exact decimal strings with up to seven fractional digits. Read models include only the terms of the selected supplier for an issued order. Comparison offers include payment terms and line quantities, unit prices and estimated delivery days.

Common responses include `401` for invalid sessions, `403` for ineligible roles, opaque `404` for out-of-scope records, `409` for changed state or invalid allocations, `412` for stale comparisons, `422` for invalid lines or quantity formats and `428` for a missing precondition. RFQ cancellation returns `RFQ_HAS_PURCHASE_ORDERS` on a current revision when an order exists.

## Defense Knowledge Pack

### 1. Which offers can a buyer compare?

Eligible offers are submitted quotations on the same issued RFQ from currently invited suppliers with active profiles and organizations. Comparison can begin with one offer. The response deadline ends submissions and selection remains available while the RFQ is issued and the Project is active. Buyers can view submitted quotation history through the existing quotation routes.

### 2. How is a selection stored and audited?

Confirmation creates an immutable `ISSUED` `PurchaseOrder` and its `PurchaseOrderItem` rows in one transaction. The order records its RFQ, quotation, supplier, issuing user, globally unique number and UTC issue time. Each line references its quotation line and captures the ordered quantity and unit price. One quotation produces at most one order, and different suppliers can receive orders from the same RFQ.

### 3. How do concurrent operations preserve quantities?

The transaction uses the same RFQ row lock as quotation writes and RFQ cancellation. It validates actor and eligibility, compares the latest ETag, and checks each selected quantity against both its offer and total remaining RFQ demand. Cancellation checks for any existing PO under the same lock before it could change allocations or invitations.

### 4. How are financial terms preserved?

Each PO inherits the issued RFQ currency and snapshots the quotation's unit prices. Quantities support three fractional digits and prices support four. The server adds scaled integer products and sends exact values. For example, `2.250 × 0.0101 ILS = 0.022725 ILS`.

### 5. What can each actor see?

Managers in the owning buyer organization can compare and monitor orders. Procurement Officers compare, issue and view orders for their assigned Projects. A supplier's active organization users with the Supplier role can view their own issued orders after catalog-profile deactivation. The supplier route exposes order terms without buyer Project IDs, buyer user IDs, allocation sources or competing quotation terms.

## Verification

| Check | Result |
| --- | --- |
| .NET Release build and unit suite | Passed with zero build warnings or errors and 241 unit tests. |
| .NET API/PostgreSQL 18 | 382 integration tests passed with zero skips. The 23 focused tests passed separately and cover scoped authorization, OpenAPI, exact terms, both issue-versus-cancellation outcomes and competing awards. |
| EF Core and PostgreSQL schema | Fresh application, populated quotation upgrade, reapplication, retained-order rollback refusal and model/snapshot parity passed. |
| React lint, unit tests and production build | Passed. The linter reported two existing React hook warnings. All 13 unit test files passed. |
| Playwright | Six RFQ, quotation and order browser checks passed, including a narrow viewport, precondition recovery and supplier routing. |
| Real HTTPS Web | Firefox passed the PostgreSQL-backed buyer comparison and issue, Manager read-only view, cancellation guard, supplier list/detail and wrong-supplier denial. TLS verification was enabled. |
| Flutter analyze and host widget/unit checks | Analysis and 227 host tests passed. The nine focused RFQ, quotation and PO widget checks also passed separately, including PO direct-link denial before a request is sent. |
| Native Android HTTPS | Pending. The device check found no connected Android target. |

Independent human review and exact-head GitHub Actions are separate acceptance gates.
