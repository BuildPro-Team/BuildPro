# Supplier Quotation MVP

An invited Supplier can offer some of the lines on an issued RFQ, save exact terms as a draft and submit before its deadline. Authorized buyers can review submitted terms. A cancelled RFQ retains the buyer’s quotation history. [Approved contract and API](../design/SUPPLIER_QUOTATION_CONTRACT.md) · [Issue #37](https://github.com/BuildPro-Team/BuildPro/issues/37)

## Implementation

- Quote drafts and submission use the same locked RFQ row as cancellation. The transaction rechecks Supplier identity, active profile, invitation and RFQ state before checking the deadline. Submission and cancellation serialize on that row.
- The two quotation tables use restrictive foreign keys, unique RFQ/Supplier and quotation/RFQ-item pairs, and quantity, price and lifecycle constraints. The additive migration follows `AddRfqs` and refuses rollback while quotations remain.
- Terms are persisted at their supplied decimal scale. Currency comes from the issued RFQ. Both clients reuse the existing authenticated transports and send the quotation ETag for draft replacement and submission.
- The buyer history includes RFQ state. [Quotation comparison and direct PO issue](PURCHASE_ORDER_MVP.md) require an issued RFQ and an eligible invitation. Buyers retain the submitted quotation history when an eligible RFQ is cancelled.

## Defense questions

1. **How does a Supplier quote only some materials?** Each draft line references an issued RFQ item. The Supplier selects the lines it can supply, and the server checks that every offered quantity is within the requested amount.
2. **What prevents a Supplier from reading a competitor’s price?** The server resolves the current Supplier profile and scopes each lookup by ownership and its own active RFQ invitation.
3. **What happens if cancellation and submission overlap?** Both transactions acquire the same RFQ row lock. A submit that acquires it after cancellation fails the invitation check. A prior committed submission remains buyer history.
4. **How is the currency enforced?** The issued RFQ supplies the authoritative currency. The server rejects mismatches, keeps amounts as exact decimals and returns the RFQ currency with the quote.
5. **How does the system handle stale edits and retain terms?** A strong ETag covers the quotation and its lines. A stale conditional edit fails, a submitted offer is immutable, and buyer history reads the same stored terms after cancellation.

## Verification

| Area | Result |
| --- | --- |
| .NET | Release build and 240 unit tests passed. |
| PostgreSQL 18.6 | 21 focused quotation, RFQ, schema and OpenAPI tests passed. Tests exercised simultaneous RFQ cancellation and submission, deadline expiry while waiting for the RFQ lock, conditional writes, confidentiality and retention. |
| EF migration | Fresh apply, populated RFQ predecessor upgrade, reapply, rollback guard and model parity passed in owned disposable databases. |
| React | Lint, 92 Node tests and production build passed with two existing lint warnings. Four focused Chromium workflows passed. A trusted Firefox HTTPS run with the real API and PostgreSQL verified draft, edit, submit, buyer reads, isolation between invited Suppliers and retained history after cancellation. |
| Flutter | Analysis and 30 focused widget, RFQ and authentication tests passed. |

Native Android HTTPS and secure-storage acceptance and independent review remain pending.
