# Record image placement proposal

Related to #94. Read [the deployment gate](../implementation/RECORD_IMAGES.md) first. Keep the public build and server discovery gate in place. This study records visual changes against the integrated client for review only.

| Surface | Intended behavior | Required observation |
| --- | --- | --- |
| Account and rail | Resolve an avatar only for the supplied user identifier. Keep initials on denial. | Sign out, switch tenants and check that stale images disappear. |
| Catalog | Preserve the material fallback during a denied or interrupted read. | Changing category must release the previous resource. |
| Buyer view | Bind a supplier listing to both material and supplier. | Switch suppliers during a pending read and reject a late response. |
| Supplier editor | Refresh the saved listing after a successful edit. | On failure retain the previous revision and provide retry. |

The earlier API variant removed the controller exclusion and changed the proxy policy. The local supplier lookup would also allow a procurement actor without a supplier scope on one path. These changes conflict with the current gate. Preserve the explicit supplier check, private storage, scoped reads, upload limits and committed-delete rules. No service registration or route edits are included.

Review the existing [API tests](../../backend/tests/BuildPro.IntegrationTests/Images/RecordImageApiTests.cs), [storage tests](../../backend/tests/BuildPro.IntegrationTests/Images/RecordImageTests.cs) and [mock browser checks](../../web/e2e/record-images.spec.js). A rollout requires independent tenant isolation evidence, recovery and retention decisions and a private storage mount.


See [the catalog preview](https://github.com/BuildPro-Team/BuildPro/pull/107) for the material drawer and supplier workflow. Remaining placement sketches follow. In each sketch the outer shell must retain its existing identity and fallback when image transport is disabled.

## web/src/components/recordImage.css

````diff
@@ -6 +6,5 @@
 .bp-avatar-photo { inline-size: 100%; block-size: 100%; object-fit: cover; border-radius: inherit; }
+a.sidebar__avatar { text-decoration: none; }
+.portfolio-featured__media:has(> .bp-uploaded-image) .portfolio-illustrative,
+.portfolio-card:has(.portfolio-card__media > .bp-uploaded-image) .portfolio-illustrative-note,
+.pcw-card-media:has(> .bp-uploaded-image) .pcw-card-media__tag > .pcw-illustrative { visibility: hidden; }
````

## web/src/features/manager-workspace/CatalogAtelier.jsx

````diff
@@ -1 +1,2 @@
+import { RecordImage } from '../../components/RecordImage.jsx'
 import { useCallback, useEffect, useId, useMemo, useState } from 'react'
@@ -3,4 +4,4 @@
 import { useProjectRead } from '../project-management/useProjectRequests.js'
+import { TopbarActions } from '../../layouts/PageChrome.jsx'
+import { usePageTrail } from '../../layouts/pageChromeContext.js'
 import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
@@ -103,2 +104,3 @@
       footer={<button type="button" className="aw-btn aw-btn--secondary" onClick={() => setOpen(null)}>{t('Close')}</button>}>
+      <RecordImage kind="materials" id={open.materialId} className="bp-record-photo" alt={t('Material image')} />
       <dl className="aw-facts">
````

## web/src/features/manager-workspace/ManagerAccountPage.jsx

````diff
@@ -1 +1,2 @@
+import { RecordImage } from '../../components/RecordImage.jsx'
 import { useState } from 'react'
@@ -4,3 +5,3 @@
 import { Symbol } from '../../components/Symbol.jsx'
+import { usePageTrail } from '../../layouts/pageChromeContext.js'
 import { t } from '../../i18n/i18n.js'
@@ -57,2 +58,4 @@
       <section className="aw-card aw-card--pad" aria-labelledby="access-title">
+        <RecordImage kind="avatars" id={user.id} edit hidePicture />
+        <RecordImage kind="organizations" id={user.organizationId} className="bp-record-mark" alt={t('Organization logo')} />
         <h2 id="access-title">{t('Role-Based Workspace Access')}</h2>
````

## web/src/features/manager-workspace/ManagerKit.jsx

````diff
@@ -1 +1,2 @@
+import { RecordImage } from '../../components/RecordImage.jsx'
 import { useEffect, useId, useRef } from 'react'
@@ -76,4 +77,6 @@

+export function Avatar({ name, userId, tone = 'soft', size = 'md' }) {
+  return <span className={`aw-avatar aw-avatar--${tone} aw-avatar--${size}`} aria-hidden="true">
+    <RecordImage kind="avatars" id={userId} className="bp-avatar-photo" fallback={initials(name)} />
+  </span>
 }
````
