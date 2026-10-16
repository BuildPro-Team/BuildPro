# BuildPro — Master Design System v1.0

> **Status:** Proposed UI standard for team approval and incremental implementation.  
> **Date:** 2026-10-13  
> **Audience:** BuildPro team, Google Stitch, Figma, AI coding assistants, React/Flutter developers.  
> **Platform:** Web-first (React proposal), mobile-specific UI guidance for the separate Flutter client.  
> **Scope:** B2B construction procurement & material supply management—not a general construction ERP.

## 0. Authority, provenance, and use

This design system is a **UI specification**, not a new business-requirements document. Treat these references in order:

1. **Approved business decisions:** `docs/design/DECISIONS.md` (D01–D06) and their invariants.
2. **Approved scope:** `docs/requirements/SCOPE_BASELINE.md`, `docs/analysis/USE_CASES.md`, `docs/ROLE_PERMISSION_MATRIX.md`.
3. **Entity/field contracts:** `docs/design/DOMAIN_MODEL.md`, `docs/design/DATA_DICTIONARY.md`, `docs/design/ERD.puml`.
4. **Architecture/security:** `docs/architecture/ARCHITECTURE_BASELINE.md`, `docs/architecture/SECURITY_AND_AUTHORIZATION.md`, `docs/architecture/ARCHITECTURE_DECISIONS.md` (respect labels **PROPOSED** and **OPEN**).
5. **Visual references:** 17 screens in the supplied Google Stitch export, including its `construct_core/DESIGN.md`. Screenshots and generated HTML are *concept references*, not authoritative implementations or approved business contracts.

**Conflict policy:** Newer D01–D06 override outdated Step 2 language when the two disagree. Business/security rules override mockup wording. A mockup is not evidence that a feature, credential, certification, API, or database field exists. Do not use Stitch demo HTML as a direct production codebase.

**Review outcome:** The 17-screen export has working `code.html` references for all screens; some of the older `screen.png` entries in that export are invalid/minimal, so use their HTML or separately saved visual references rather than treating an unreadable preview as final visual evidence.

### Goal

Create a **cohesive but not repetitive** UI. Keep brand identity, reusable components and user expectations consistent, while choosing a different layout pattern for different jobs. Use a shared API/roles/business rules across Web and Mobile; do not reproduce the desktop shell in Flutter.

## 1. Brand foundation

**Brand direction:** *Modern Construction-Tech SaaS*. Personality: dependable, precise, organized, pragmatic, modern. Visual motifs may be inspired by architectural geometry and construction materials, but must never reduce usability.

- **Name:** BuildPro.
- **Logo:** Use one approved BuildPro symbol/wordmark asset consistently. Existing Stitch screens illustrate a building-inspired mark; a master vector source has not been supplied/approved. Do **not** regenerate a slightly different mark for each page or treat any placeholder icon as an official logo.
- **Typography:** Inter for Latin-based interface text. Select and test an appropriate Arabic family only if Arabic UI/RTL becomes an approved requirement.
- **Theme:** Light content canvas with a dark navy authenticated Web sidebar. This is **not** approval of full dark mode.
- **Marketing vs application:** Landing Page may use richer product storytelling; authenticated workspaces prioritize actions and legibility.

### 1.1 Color tokens

| Token | Value | Purpose |
|---|---|---|
| `--bp-navy` | `#0F172A` | Navigation/sidebar, high-emphasis brand, dark surfaces |
| `--bp-amber` | `#F59E0B` | Primary CTA, selected-step/priority accent; use sparingly |
| `--bp-canvas` | `#F8FAFC` | Main app background |
| `--bp-surface` | `#FFFFFF` | Cards, forms, tables, drawers |
| `--bp-text` | `#1E293B` | Main text |
| `--bp-muted` | `#64748B` | Supporting text |
| `--bp-disabled` | `#94A3B8` | Disabled metadata, where contrast is sufficient |
| `--bp-border` | `#E2E8F0` | Separators/borders |
| `--bp-success` | `#16A34A` | Positive/confirmed outcomes |
| `--bp-warning` | `#D97706` | Deadline/attention, excluding destructive outcomes |
| `--bp-danger` | `#DC2626` | Errors, destructive actions, severe issue indicators |
| `--bp-info` | `#2563EB` | Informational/non-destructive status |

**Accessibility rule:** Color alone never expresses business status. Add text/icon and contrast-aware foreground/background pairs. Amber with white text is often too low contrast; use dark text on amber, or a darker amber button if white text is required and the contrast is verified. Do not indiscriminately use `#94A3B8` for small text on white.

### 1.2 Example CSS custom properties

```css
:root {
  --bp-navy: #0f172a;
  --bp-amber: #f59e0b;
  --bp-canvas: #f8fafc;
  --bp-surface: #ffffff;
  --bp-text: #1e293b;
  --bp-muted: #64748b;
  --bp-disabled: #94a3b8;
  --bp-border: #e2e8f0;
  --bp-success: #16a34a;
  --bp-warning: #d97706;
  --bp-danger: #dc2626;
  --bp-info: #2563eb;
  --bp-focus: #2563eb;
}
```

The earlier Stitch `construct_core/DESIGN.md` contains an inconsistent `primary: '#000000'` despite describing navy as brand primary. **Use `#0F172A` as the proposed BuildPro brand primary**; reconcile generated source tokens before any production styling. A machine-readable companion is supplied as `docs/ui/buildpro.tokens.json`.

### 1.3 Typography, spacing and geometry

| Semantic style | Desktop suggestion | Notes |
|---|---|---|
| Page heading | 28px / 36px, 600 | 24px / 32px on narrow screens |
| Section heading | 20–22px / 28px, 600 | Avoid all-uppercase long labels |
| Card title | 16px / 24px, 600 | One or two lines |
| Body | 14–16px / 20–24px, 400 | Main reading sizes |
| Label | 12–14px / 16–20px, 500–600 | Do not rely on placeholder-only labels |
| Table | 13–14px / 18–20px | Responsive and scannable |
| Code/data | 13px, tabular digits | IDs, amounts, quantities |

- **Spacing scale (px):** `4, 8, 12, 16, 24, 32, 48, 64`; choose from tokens, not arbitrary one-off gaps.
- **Corner radii:** `6, 10, 14` px for small/standard/large containers; fully rounded for avatar or compact chips only.
- **Borders:** 1px default; shadow only when it clarifies layering.
- **Touch target:** target at least 44×44px for primary mobile interactions.
- **Layout:** desktop sidebar roughly 224–256px (adaptive, not a fixed product contract); content with adequate outer padding; avoid long full-width reading lines.
- **Responsiveness:** desktop >= 1200px, tablet roughly 768–1199px, compact web < 768px are implementation starting points requiring visual testing, not an approved browser-support matrix.

## 2. Layout system: share components, not page compositions

**Anti-pattern:** Sidebar → exactly 4 KPI cards → identical white data table → another 3 white cards on every screen.

**Correct approach:** Select a layout family based on task and content. Two different pages may share the exact same `Button`, `Table`, `StatusBadge`, `Breadcrumb` and navigation but have very different compositions.

| Pattern | Primary purpose | Suggested composition | BuildPro examples |
|---|---|---|---|
| `MarketingStory` | Explain value to visitors | Hero + product mockup + workflow visuals + benefits + footer | Public Landing |
| `AuthenticationSplit` | Focused login | Compact form + optional contextual product panel | Login |
| `OperationsDashboard` | Monitor/action | Limited KPI row + actionable queues + exceptions + activity | Manager Dashboard |
| `ProjectGallery` | Browse projects | Visual project cards **or** sortable table, user-selected | Projects Management |
| `ContextOverview` | Understand one record/project | Short project header, tabs, action summary, related sections | Project Details |
| `FocusedForm` | Create/update single entity | One readable form + inline validation + minimal context | Create/Edit Project |
| `TeamDirectory` | People and membership | Compact members grid/list + invite/add drawer | Project Team |
| `TaskWorkspace` | Assigned work | List or status board, same underlying task data | Project Tasks |
| `RequestComposer` | Specify material demand | Repeatable material rows + summary; no financial or fleet tools | Create Material Request |
| `ApprovalDesk` | Decide and record reason | Read-only facts + compact decision panel + decision history | Manager Approval |
| `ProcurementBoard` | Monitor RFQs | Status-grouped RFQ cards **or** table; deadline/response counts | RFQ Management |
| `MultiStepWizard` | Complex, constrained entry | Project/currency → eligible source items → suppliers → review | Create RFQ |
| `SupplierPricingDesk` | Respond to RFQ | Items and pricing inputs + fixed RFQ currency + quote summary | Supplier Quotation |
| `ComparisonWorkspace` | Evaluate commercial bids | Wide side-by-side matrix + coverage warnings + decision panel | Quotation Comparison |
| `ShipmentTimeline` | Monitor deliveries | Shipment events + partial quantities + issues | Delivery tracking, future |
| `ReceivingChecklist` | Record site acceptance | Large touch targets, per-item quantities, discrepancy photo UI | Site Receiving, Mobile-first |

**Pattern rules:**

1. Never show both a complete card view and a complete table view of the same dataset at the same time. Use a toggle and preserve filters.
2. No compulsory four-KPI-row rule: use only metrics that are actionable, defined and authorized.
3. Display project photography on portfolio/overview surfaces, not as decoration on every form or transaction screen.
4. `Create RFQ` wizard represents **UI steps**, not invented backend states or new business approvals.
5. Kanban is allowed as a presentation for documented statuses; it must not add drag-and-drop status changes until permitted transitions and permissions are known.
6. Comparison should use available width and sticky contextual labels rather than squeezing the content into narrow cards.
7. For dense operations tables: filters, sorting, pagination, responsive overflow and accessible actions matter more than decorative imagery.
8. Put the primary action where the user's current task makes it obvious; do not repeat competing primary buttons.

## 3. Shared component contracts

Reusable components should be specified once and consumed by layouts.

| Component | Variants / behaviors | Notes |
|---|---|---|
| `AppShell` | buyer / supplier / admin | Different authorized navigation, same brand |
| `Topbar`, `Sidebar`, `Breadcrumb` | desktop / collapsed / compact | Breadcrumb reflects the current screen |
| `Button` | primary, secondary, quiet, destructive; loading/disabled | Never fake completion before server response |
| `TextField`, `NumberField`, `Select`, `DateField` | default, focus, invalid, read-only | Form labels always visible |
| `DataTable` | empty, loading, filtered, paginated, overflow | Actions remain keyboard-accessible |
| `Card`, `ProjectCard`, `MaterialRow`, `SupplierCard` | neutral, selected, attention | Thumbnail optional and informative |
| `StatusBadge` | approved state dictionary only | Explicit text + icon, not color only |
| `Tabs`, `ViewToggle`, `Stepper` | controlled selection | Reflects view state; not fake backend state |
| `ConfirmDialog`, `SideDrawer` | confirm/cancel, loading, error | Confirm irreversible decisions |
| `Toast`, `InlineAlert`, `FormError` | success, warning, error, info | Specific actionable messages |
| `ActivityTimeline` | timestamp/actor/event/link | Only authorized records |
| `FileThumbnail`, `ImageAttachment` | placeholder, loaded, error | Respect upload and MIME constraints when specified |
| `Skeleton`, `EmptyState`, `PermissionDenied` | dedicated contexts | Empty states guide next authorized action |

Suggested React component boundaries (implementation **proposal**, not completed code):

```text
web/src/
  app/                 # routing, providers, top-level layouts
  design-system/       # tokens, primitives, icons, status presentation
  components/          # AppShell, DataTable, Drawer, Wizard, etc.
  features/
    projects/
    material-requests/
    approvals/
    rfqs/
    quotations/
    purchase-orders/
    deliveries/
    catalog/
    messaging/
```

Do not select a component library (e.g. shadcn/ui or another), state manager or CSS framework as **approved** until tested with the team's project setup. The shared components can be implemented using the eventual choices.

## 4. Web roles and navigation

**Authorized shell variants:**

- **Manager:** Dashboard, Projects/Tasks, Material Requests (view), Approvals, read-only Procurement/Delivery visibility, Reports, Notifications, Messages, Company/Users according to permission.
- **Site Engineer:** Assigned Projects/Tasks, My Material Requests, Delivery & Receiving, Notifications, Messages; no manager-only approval or quote editing.
- **Procurement Officer:** Assigned Projects (authorized read), Materials & Suppliers, RFQs, Quotations/Comparison, Purchase Orders, Delivery tracking, Messages/Notifications.
- **Supplier:** Dashboard, explicit RFQ Invitations, My Quotations, Own Purchase Orders, Own Deliveries, authorized Messages/Notifications, Profile/Catalog. **Never** show company-wide project directory or competitor quotes.
- **System Administrator:** Platform administration only; no automatic permission to read buyer commercial transactions.

A multi-role user can receive permitted capabilities after **resource-level** checks. Hiding navigation items is UX only; **ASP.NET Core API must enforce** authorization and org/resource scoping. No role-selection UI at login to elevate privileges.

### 4.1 Mobile is a separate UX, not a scaled-down desktop

Flutter should use the same **semantic brand tokens, API contracts, role permissions, terminology and status meanings**. Build mobile-specific components and navigation:

- Bottom navigation for the few most common authorized destinations.
- Compact cards, full-screen forms, sheets/dialogs, camera/photo attachment where the requirement permits it.
- **Site Engineer:** view assigned task → create material request → track approval → verify shipment/record discrepancy.
- **Supplier:** invitation → prepare quotation → view issued PO → update delivery.
- Large touch targets, accessible numeric entry, understandable quantity/unit formatting, robust network-error states.
- Avoid promising offline writes, push notifications, live GPS, or device features until decided and implemented.

## 5. Business rules: mandatory UI guardrails

These are derived from **approved** Step 3 D01–D06 and related invariants, not from a Stitch mockup.

| Source | Required UI treatment |
|---|---|
| D01 | Approved Material Requests are **read-only**. New requirements use new request + Manager approval. During review, content frozen; returned requests may be revised by authorized requester. |
| D02 | RFQ cancellation is controlled. Draft/unawarded issued RFQ may be eligible; once an associated PO exists, **do not offer an executable cancel action**. Keep history; backend makes final determination. |
| D03 | One ISO 4217 currency per RFQ, fixed on issue and inherited by Quotes/POs. No auto-FX or mixed-currency total. |
| D04 | State-changing actions are **named business commands**, not free-form status dropdowns. Exact states and edges remain OPEN; do not promote mockup labels to DB enums. |
| D05 | Site Engineer confirms each DeliveryItem receiving **once**; confirmed received/accepted quantities are immutable. Multiple deliveries/partial shipments remain possible. |
| D06 | Supplier only sees invited or owned RFQs/quotes/POs/deliveries and authorized conversations. Invitation does not imply general Project access. |
| RFQ sourcing | One RFQ belongs to one Project and may source eligible items from multiple approved requests in that Project; **`RFQItemSource` is the only persisted provenance junction**, not `RFQMaterialRequest`. |
| Selection/PO | Procurement Officer selects supplier (no automatic cheapest-bid decision or extra manager approval); one RFQ may result in multiple POs, each with one supplier. |

Additional guards: do not show accounting, payroll, full inventory, Gantt/CPM, marketplace, GPS/fleet, AI supplier selection, automatically issued RFQs/POs, live sync/integrations or fabricated certifications. Exact session policy, status codes, admin exception rights, attachment and partial-quotation editing rules may be **OPEN** and require confirmation before hard-coded behavior.

## 6. Information design and demo-data quality

- Reuse stable fictional entities for all sample screens: `Al-Nour Construction`, `Al-Nour Residential Complex`, project reference `PRJ-2026-001` (*display-only context pending Project schema decision*), and consistent participating users.
- **Never conflate a material request count, RFQ count, PO count and Delivery count** as one pipeline stage of the same objects.
- For quantities, always display **number + unit** and match the material category (e.g. concrete m³, rebar tons, cement bags). Maintain original quantities across detail/list/comparison screens.
- Use **explicit dates** in static demo designs rather than dynamic “tomorrow” mismatches.
- Do not sum monetary amounts across RFQs or currencies without valid, same-currency/comparable-coverage definitions.
- Separate formal `Project.status` from descriptive construction phase. Neither `Project Code`, `Location`, nor `Construction Phase` is established as an editable `Project` field by the current logical model; do not silently add them to forms/APIs.
- Show how missing/partial quotations affect coverage instead of treating all offers as equivalent.
- Never claim fabricated metrics (SLA, budget, ISO certification, “256-bit token,” cryptographic ledger, real-time sync).
- Use a shared, versioned mock-data fixture during development; **one source of truth** for records referenced on several screens.

## 7. Media and icon policy

**Appropriate use of images:** public marketing, project gallery/overview thumbnails, optional supplier/product-category thumbnails, discrepancy photo evidence where supported. Use no large decorative photos on login forms, approval decisions, lengthy item entry or sensitive comparison tables merely for variety.

- Images in demo designs must be labeled illustrative, not proof of the exact fictional site.
- In production, use owned/licensed assets or explicit user uploads with access controls; do not directly ship unsourced internet images from mockups.
- Retain aspect ratios and use consistent crops for similar cards; provide fallback when missing.
- Use one icon family (Lucide-like outline treatment); avoid mixing emoji, filled clipart and inconsistent brand marks.
- Keep logos as reusable assets—never ask generative AI to improvise the logo differently on each screen.

## 8. Responsive behavior and accessibility acceptance

- Test full pages at approximately 1440, 1024, 768 and 390px widths; these are QA targets, not deployment commitments.
- Desktop data matrices may scroll horizontally **with visible discoverability**; sticky row/column labels when helpful.
- Keyboard navigation works through search, filters, rows, menus, forms, stepper and confirmation dialogs.
- Form inputs have visible labels, relevant errors and action states; no auto-submitting destructive actions.
- Semantic headings/regions, appropriate ARIA labels, clear focus indication and accessible text contrast.
- Loading, empty, forbidden, validation error, server error and success states are deliberately designed.
- Distinguish blocked-by-permission from cannot-perform-due-to-business-state in UX copy where safe.
- Display server-reported status/permissions; never use mock frontend guards as the authoritative rule engine.

## 9. Screen inventory baseline (17 Stitch Web screens)

| # | Existing screen | Recommended layout family | Current stage |
|---|---|---|---|
| 01 | Manager Dashboard | `OperationsDashboard` | Visual reference |
| 02 | Public Landing Page | `MarketingStory` | Visual reference |
| 03 | Login & Authentication | `AuthenticationSplit` | Visual reference |
| 04 | Projects Management | `ProjectGallery` | Visual reference |
| 05 | Project Details | `ContextOverview` | Visual reference |
| 06 | Create New Project | `FocusedForm` | Visual reference |
| 07 | Edit Project | `FocusedForm` | Visual reference |
| 08 | Project Team | `TeamDirectory` | Visual reference |
| 09 | Project Tasks | `TaskWorkspace` | Visual reference |
| 10 | Material Requests Management | request list/cards | Visual reference |
| 11 | Create Material Request | `RequestComposer` | Visual reference |
| 12 | Material Request Details | record details + history | Visual reference |
| 13 | Manager Approval Review | `ApprovalDesk` | Visual reference |
| 14 | RFQ Management | `ProcurementBoard` | Visual reference |
| 15 | Create RFQ | `MultiStepWizard` | Visual reference; **wizard is a recommendation** |
| 16 | Supplier RFQ / Quotation | `SupplierPricingDesk` | Visual reference |
| 17 | Quotation Comparison / Selection | `ComparisonWorkspace` | Visual reference |

**Important:** Existing screens are **prototypes**, not validated operational acceptance criteria. Future core screens (POs, deliveries, receiving, materials, supplier catalog, messaging, notifications, mobile) should be generated from this system plus approved requirements without first making a full page-by-page Figma set.

## 10. Workflow for AI-driven implementation

### Phase A — Lock UI foundation (short)

1. Team checks this document, approves brand colors/type/logo and selects a minimal shared component approach.
2. Create the reusable `AppShell`, `Button`, `Input`, `StatusBadge`, `DataTable`, `Card`, `Dialog`, `Toast` and spacing tokens.
3. Build **three deliberately different pilot screens**: `Projects Management` (`ProjectGallery`), `Create RFQ` (`MultiStepWizard`), `Quotation Comparison` (`ComparisonWorkspace`). Check that they share visual language but do **not** have identical page composition.
4. Test them at desktop and compact widths before scaling to other features.

### Phase B — Build by vertical slice

For each approved feature: confirm use case + authorized actor → pick page pattern → compose existing primitives → implement API contract integration → implement loading/empty/error states → test access controls and business invariants → perform responsive UX QA. **Do not** design all ~50 screens before any code is functional.

### Phase C — Use Figma only where it adds value

Create one optional Figma file with: foundation/tokens, shared components, three representative screens, and high-risk workflow prototypes. Do not require pixel-perfect mocks of every CRUD screen. Stitch remains a visual exploration tool rather than a source of business truth.

### Recommended delivery order

1. Shared Web shell, token implementation, navigation + authentication UX.
2. Pilot patterns (Projects, RFQ wizard, quotation comparison) with mock data.
3. Real **ASP.NET Core** API integration and PostgreSQL work after relevant ADR/provider/auth decisions are verified.
4. Material Request → approval → RFQ → quote → award → PO → receiving slices, incrementally.
5. Separate Flutter UI kit and focused mobile flows with the same backend/API semantics.

## 11. Ready-to-use AI coding instruction

Paste this as the **task preamble** when assigning an approved BuildPro UI feature to Codex or another code assistant (replace bracketed values):

```text
You are implementing BuildPro, a B2B construction procurement platform.
Read docs/ui/BUILDPRO_DESIGN_SYSTEM.md first, then docs/requirements/SCOPE_BASELINE.md,
docs/ROLE_PERMISSION_MATRIX.md, docs/design/DECISIONS.md,
docs/design/DOMAIN_MODEL.md and relevant architecture/security documents.

Feature: [FEATURE NAME]
Actor and permitted operation: [ACTOR + USE CASE]
Pattern: [ONE LAYOUT FAMILY from the design system]

Requirements:
- Follow BuildPro colors, typography, spacing, reusable components and access rules.
- Give this screen a purpose-fit composition; do NOT replicate the Dashboard template.
- Do not invent new business roles, persisted fields, state transitions or features.
- Treat Stitch screenshots as style guidance, never as secure/authoritative backend behavior.
- Preserve organization/resource authorization, explicit loading/error/empty states,
  and the approved D01–D06 invariants.
- Use a single shared visual component system and source-of-truth mock/API data.
- Implement responsive UI and test basic keyboard/accessibility behavior.
- If any necessary requirement is OPEN or contradictory, stop at that specific
  decision and report it; do not silently guess.

First perform a read-only repo inspection; then propose touched files and tests.
Make minimal, reviewable changes and validate build/lint/tests when tooling exists.
```

### Before accepting any AI-generated page

- [ ] Uses the **right layout family**, not a generic dashboard clone.
- [ ] Uses shared design tokens and components; does not invent brand variants.
- [ ] Matches the requested actor, tenant and record permissions.
- [ ] Demonstrates correct state/actions and respects D01–D06.
- [ ] No unapproved fields, security claims, certifications, budgets, GPS, Gantt or AI sourcing.
- [ ] Uses legitimate record identifiers, dates, quantities and units.
- [ ] Has default, loading, empty/error, validation and success states as applicable.
- [ ] Tested at desktop and compact widths; basic accessibility checked.
- [ ] API/navigation is real or explicitly marked as mocked (no fake successful persistence).
- [ ] Files/tests follow current repository architecture; no redundant UI frameworks.

## 12. Open decisions and change control

**Not finalized by this UI document:** final logo vector/export, exact statuses/transition edges, final authentication storage/session policy, supplier partial-quote edits, how System Administrator exceptional access works, whether `Project Code/Location/Construction Phase` become persisted fields, final React styling/component library, definitive Flutter navigation and Arabic/RTL requirement.

To modify the design system:

1. State the UI/UX problem and affected components.
2. Check approved requirements/ADRs and whether data model/API change is required.
3. Update this document and companion tokens together; version the change.
4. Validate the change on one representative page before propagating.
5. Never change business requirements implicitly through a visual redesign.

**v1.0 sign-off:** proposed for Ahmad + Alaa review. Once they approve the tokens/pattern rules, treat this file as the canonical UI visual specification for new BuildPro work. A new business decision still requires its own explicit review.
