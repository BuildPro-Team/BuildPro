# Record Images

The [Issue #94](https://github.com/BuildPro-Team/BuildPro/issues/94) draft extracts private Project images, shared Material images, Supplier listing images, organization logos and avatars. React and Android-first Flutter use the existing authorized Project, catalog, Supplier and account screens. Organization logo management awaits the approved policy and an owning workspace. Delivery attachments and images for Material Requests, Purchase Orders, Quotations and RFQs have no source contract in this batch.

## SEC-11 deployment gate

[SEC-11](../architecture/SECURITY_AND_AUTHORIZATION.md) and [ADR-012](../architecture/ARCHITECTURE_DECISIONS.md#14-adr-012--files-and-attachments) remain open. The project owner must record approval of the record/write matrix, private storage provider and restricted deployment mount, metadata retention, backup and recovery. Independent review must verify tenant boundaries and isolated production-style storage. The distributed API excludes the image controller from route discovery in all environments. Only the integration test host removes the discovery gate in process. A runtime root path does not activate endpoints.

The normal client builds show fallback art. Mocked previews may opt in with VITE_BUILDPRO_RECORD_IMAGES_PREVIEW=true for Web and --dart-define=BUILDPRO_RECORD_IMAGES_PREVIEW=true for Flutter. These options only connect image components to their existing session transports.

## Proposed storage and access

PostgreSQL stores one nullable internal object key on each of five existing record tables. The API keeps re-encoded JPEG or PNG bytes in a dedicated private local directory outside the application and Web roots. Objects use server-generated opaque names. The adapter rejects traversal, symbolic links and broadly accessible storage. Provision the directory for the API service identity alone on Linux or on a private D: volume on Windows. Mount it only into the API container. Include the Web preview's image blob policy and streaming request limits in the later deployment review.

Reads and writes re-check the owning record and current account. Project reads follow tenant membership and Manager scope. Active Projects allow Manager image writes. Shared Material images follow the existing catalog roles, with writes limited to Procurement Officers. Active Suppliers may edit their own listing images. Procurement Officers use the visible Supplier directory's Supplier/material pair. Organization logos are readable by members and platform administrators, with proposed edits limited to platform administrators. Avatars are self-editable, with reads limited to the subject, active peers in the same organization, and platform administrators. Platform administrators receive no Project or Supplier commercial access from this feature.

Uploads require JPEG/PNG, at most 5 MiB and 4096 ? 4096 pixels. A bounded decoder verifies actual format and re-encodes a still image without source metadata. Cookie writes use the existing same-origin CSRF flow and Android uses its existing bearer transport. Every data download is authorized and marked no-store. Writes require the current image revision. Error bodies expose status and a stable code and omit internal storage details.

## Consistency and recovery

A replacement stages a new file, then writes the metadata in a transaction that re-checks authorization and the previous key. Deletion clears metadata first. The old file is removed only after a confirmed commit. Deterministically rejected replacements discard their staged file. Uncertain commits and failed cleanup retain files for reconciliation. With image writes stopped, back up metadata and binary storage together before reconciling. Compare the five tables' live keys against the directory. Investigate a missing referenced file before deleting any unreferenced file. Preserve files from uncertain transactions until reconciliation confirms they are unreferenced.

The additive nullable columns preserve existing rows. Use the normal reviewed PostgreSQL migration path before deploying a build that reads the new model. Rolling back to the older API can preserve the columns and files. The migration's Down operation drops metadata and requires an explicit backup and retention decision.

The verified dependency branch inherits the critical Vite advisory patched separately in [PR #92](https://github.com/BuildPro-Team/BuildPro/pull/92). Record Images does not require Admin. Use the independently reviewed toolchain patch before release.

## Local verification

The following checks passed on implementation commit `1792bf17e15b0e27c1c68bff7e7967e4dc595dbf`.

| Check | Result |
| --- | --- |
| .NET Record Images integration tests on Ubuntu with a fresh PostgreSQL 18.7 cluster | 10 passed, including authenticated downloads, cross-tenant denial, CSRF, upload validation, concurrent writes, migration/model parity and controller exclusion in Production and Testing. |
| Web production and mocked-preview builds and Playwright Record Images checks | Both builds passed. One default-build case verified fallback rendering with no image API requests. Six opt-in mocked preview cases passed. |
| Flutter Record Images widget tests | Three passed, covering disabled transport, conditional removal and denied status. |

The PostgreSQL run used loopback only, SCRAM authentication, a restricted test database owner and the repository's Linux disposable-database proof check. The bootstrap login was disabled before the tests ran. The cluster was stopped afterward. The browser preview used mocked API responses.

These results support review of the draft. Production route exposure, deployment storage, and the SEC-11 access and retention decisions still require the approvals above.
