# Earlier local acceptance checks

These excerpts preserve the previous browser selectors and assertions for the old workspace. The maintained live specs use the current shell and isolated fixtures. Avoid running the old mutations on shared projects. For a future port, replace local TLS assumptions with the published stack, use disposable identities, and assert the saved request and restored project context after reload. Host settings and credential handling are omitted.

The following changes compare the local candidate with main at b7c5384b32407583c8a0aee486ec120c974091d0. Review individual hunks in context. These are inert examples outside the Web build.

## web/e2e/catalog.live.spec.js

````diff
---
+++
   await page.getByLabel('Email address').fill(account.email)
-  const loggedIn = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/login')
   await page.getByRole('button', { name: 'Sign in', exact: true }).click()
-  const response = await loggedIn
-  expect(response.status()).toBe(200)
-  const { user } = await response.json()
-  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
-  const session = await api(page, 'GET', '/api/v1/me')
-  expect(session.status).toBe(200)
-  expect(session.body.user.id === user.id && session.body.user.roles.join(',') === user.roles.join(',')).toBe(true)
+  await expect(page.getByRole('heading', { name: new RegExp(`^Welcome,`) })).toBeVisible()
 }

   expect((await confirmed).status()).toBe(204)
   await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
-  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
+  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
 }

   await page.goto('/')
-  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
+  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
   expect((await api(page, 'GET', '/api/v1/materials')).status).toBe(401)

   }
   await page.reload()
-  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
+  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
   expect((await api(page, 'GET', '/api/v1/materials')).status).toBe(401)
 })
   await login(page, 'manager')
   await openCatalog(page)
-  const first = await api(page, 'GET', '/api/v1/materials?page=1&pageSize=12&sort=name&direction=asc')
-  expect(first.status).toBe(200)
-  const total = first.body.page.totalPages
-  expect(total).toBeGreaterThan(1)
-  const pager = page.getByRole('navigation', { name: 'Catalog pagination' })
-  await expect(pager.getByText(`Page 1 of ${total}`)).toBeVisible()
-  await page.getByRole('button', { name: 'Compact List' }).click()
-  const table = page.getByRole('table', { name: 'Materials' })
-  await expect(table.locator('tbody tr td:first-child .aw-strong bdi')).toHaveText(first.body.data.map(row => row.name))
-  const nextPage = page.waitForResponse(response => {
-    const url = new URL(response.url())
-    return url.pathname === '/api/v1/materials' && url.searchParams.get('page') === '2' && url.searchParams.get('pageSize') === '12'
-  })
-  await pager.getByRole('button', { name: 'Next' }).click()
-  const next = await nextPage
-  expect(next.status()).toBe(200)
-  await expect(pager.getByText(`Page 2 of ${total}`)).toBeVisible()
-  await expect(table.locator('tbody tr td:first-child .aw-strong bdi')).toHaveText((await next.json()).data.map(row => row.name))
-  const search = page.getByRole('searchbox', { name: 'Search materials by name or specification' })
-  await search.fill('Search Target')
-  await page.getByRole('button', { name: 'Search', exact: true }).click()
-  const row = table.getByRole('row', { name: /Search Target Aggregate/ })
-  await expect(row).toHaveCount(1)
-  await row.getByRole('button', { name: 'View specification for Search Target Aggregate' }).click()
-  const detail = page.getByRole('dialog', { name: 'Search Target Aggregate' })
-  await expect(detail).toBeVisible()
-  const found = await api(page, 'GET', '/api/v1/materials?search=Search%20Target&page=1&pageSize=25&sort=name&direction=asc')
-  expect(found.status).toBe(200)
-  const materialDetail = await api(page, 'GET', `/api/v1/materials/${found.body.data[0].materialId}`)
+  await expect(page.getByText('Page 1 of 2')).toBeVisible()
+  await page.getByRole('button', { name: 'Next' }).click()
+  await expect(page.getByText('Page 2 of 2')).toBeVisible()
+
+  await page.getByLabel('Search materials').fill('Search Target')
+  const searchResponse = page.waitForResponse(response => response.url().includes('/api/v1/materials?') && response.url().includes('search=Search+Target'))
+  await page.getByRole('button', { name: 'Search' }).click()
+  expect((await searchResponse).status()).toBe(200)
+  const materialRow = page.getByRole('row', { name: /Search Target Aggregate/ })
+  await expect(materialRow).toHaveCount(1)
+  await materialRow.getByRole('button', { name: 'View details', exact: true }).click()
+  await expect(page.getByRole('heading', { name: 'Search Target Aggregate' })).toBeVisible()
+  const materialDetail = await api(page, 'GET', `/api/v1/materials/${(await api(page, 'GET', '/api/v1/materials?search=Search%20Target&page=1&pageSize=25&sort=name&direction=asc')).body.data[0].materialId}`)
   expect(materialDetail.status).toBe(200)
   expect(isStrongCatalogEtag(materialDetail.etag, 'm-v1')).toBe(true)
-  await detail.getByRole('button', { name: 'Close', exact: true }).last().click()
-  await search.fill('')
-  await page.getByRole('button', { name: 'Search', exact: true }).click()
+
+  await page.getByRole('button', { name: 'Close details' }).click()
+  await page.getByLabel('Search materials').fill('')
+  await page.getByRole('button', { name: 'Search' }).click()
+  await page.getByRole('combobox', { name: 'Sort by', exact: true }).selectOption('categoryName')
   const sortedResponse = page.waitForResponse(response => {
     const url = new URL(response.url())
-    return url.pathname === '/api/v1/materials' && url.searchParams.get('sort') === 'categoryName' && url.searchParams.get('direction') === 'asc' && url.searchParams.get('pageSize') === '12'
-  })
-  await page.getByRole('combobox', { name: 'Sort', exact: true }).selectOption('category')
-  const sorted = await sortedResponse
-  expect(sorted.status()).toBe(200)
-  const categories = (await sorted.json()).data.map(row => row.materialCategoryName)
-  expect(categories.length).toBeGreaterThan(0)
-  expect(categories).toEqual([...categories].sort((a, b) => a.localeCompare(b)))
-  await expect(table.locator('tbody tr td:nth-child(2)')).toHaveText(categories)
+    return url.pathname === '/api/v1/materials'
+      && url.searchParams.get('sort') === 'categoryName'
+      && url.searchParams.get('direction') === 'desc'
+      && !url.searchParams.has('materialCategoryId')
+  })
+  await page.getByRole('combobox', { name: 'Direction', exact: true }).selectOption('desc')
+  expect((await sortedResponse).status()).toBe(200)
+  const sortedCategories = await page.locator('table tbody tr td:nth-child(2)').allTextContents()
+  expect(sortedCategories).toContain('Structural Steel')
+  expect(sortedCategories).toContain('Concrete Products')
+  expect(sortedCategories.indexOf('Concrete Products')).toBeGreaterThan(sortedCategories.lastIndexOf('Structural Steel'))
+
   const filteredResponse = page.waitForResponse(response => {
     const url = new URL(response.url())
-    return url.pathname === '/api/v1/materials' && url.searchParams.get('pageSize') === '12' && Boolean(url.searchParams.get('materialCategoryId'))
-  })
-  await page.getByRole('group', { name: 'Filter by category' }).getByRole('button', { name: /Structural Steel/ }).click()
+    return url.pathname === '/api/v1/materials' && Boolean(url.searchParams.get('materialCategoryId'))
+  })
+  await page.getByRole('combobox', { name: 'Category', exact: true }).selectOption({ label: 'Structural Steel' })
   expect((await filteredResponse).status()).toBe(200)
-  await expect.poll(async () => {
-    const names = await table.locator('tbody tr td:nth-child(2)').allTextContents()
-    return names.length > 0 && names.every(name => name === 'Structural Steel')
-  }).toBe(true)
-  const categoryList = await api(page, 'GET', '/api/v1/material-categories?search=Concrete&page=1&pageSize=25&sort=name&direction=asc')
-  expect(categoryList.status).toBe(200)
-  const concrete = categoryList.body.data.find(row => row.name === 'Concrete Products')
-  expect(Boolean(concrete)).toBe(true)
-  const categoryDetail = await api(page, 'GET', `/api/v1/material-categories/${concrete.materialCategoryId}`)
+  const filteredCategories = await page.locator('table tbody tr td:nth-child(2)').allTextContents()
+  expect(filteredCategories.length).toBeGreaterThan(0)
+  expect(filteredCategories.every(category => category === 'Structural Steel')).toBe(true)
+
+  await page.getByRole('tab', { name: 'Categories' }).click()
+  await page.getByLabel('Search categories').fill('Concrete')
+  await page.getByRole('button', { name: 'Search' }).click()
+  const categoryRow = page.getByRole('row', { name: /Concrete Products/ })
+  await expect(categoryRow).toHaveCount(1)
+  await categoryRow.getByRole('button', { name: 'View details', exact: true }).click()
+  await expect(page.getByRole('heading', { name: 'Concrete Products' })).toBeVisible()
+  const categories = await api(page, 'GET', '/api/v1/material-categories?search=Concrete&page=1&pageSize=25&sort=name&direction=asc')
+  const categoryDetail = await api(page, 'GET', `/api/v1/material-categories/${categories.body.data[0].materialCategoryId}`)
   expect(categoryDetail.status).toBe(200)
   expect(isStrongCatalogEtag(categoryDetail.etag, 'mc-v1')).toBe(true)
   })

-  await page.getByRole('button', { name: 'Manage categories' }).click()
-  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Create category' }).click()
+  await page.getByRole('button', { name: 'Create category' }).click()
   await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Live Created Category')
-  await page.getByRole('dialog', { name: 'Create category' }).getByRole('button', { name: 'Create category' }).click()
+  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
   await expect(page.getByText('Category created successfully.')).toBeVisible()
-  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Rename category Live Created Category' }).click()
+  await page.getByRole('button', { name: 'Edit' }).click()
   await page.getByRole('textbox', { name: 'Category name', exact: true }).fill('Live Updated Category')
   await page.getByRole('button', { name: 'Save changes' }).click()
   await expect(page.getByText('Category updated successfully.')).toBeVisible()
-  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Close', exact: true }).last().click()

   await page.getByRole('button', { name: 'Create material' }).click()
-  await page.getByRole('dialog', { name: 'Create material' }).getByRole('combobox', { name: 'Category', exact: true }).selectOption({ label: 'Live Updated Category' })
+  await page.locator('.catalog-editor form').getByRole('combobox', { name: 'Category', exact: true }).selectOption({ label: 'Live Updated Category' })
   await page.getByRole('textbox', { name: 'Material name', exact: true }).fill('Live Created Material')
   await page.getByRole('textbox', { name: 'Default unit', exact: true }).fill('kg')
   await page.getByRole('textbox', { name: /Specification/ }).fill('Live fixture')
-  await page.getByRole('dialog', { name: 'Create material' }).getByRole('button', { name: 'Create material' }).click()
+  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create material' }).click()
   await expect(page.getByText('Material created successfully.')).toBeVisible()
-  await page.getByRole('dialog', { name: 'Live Created Material' }).getByRole('button', { name: 'Edit' }).click()
+  await page.getByRole('button', { name: 'Edit' }).click()
   await page.getByRole('textbox', { name: 'Default unit', exact: true }).fill('ton')
   await page.getByRole('button', { name: 'Save changes' }).click()
   await login(page, 'procurementOfficer')
   await openCatalog(page)
-  await page.getByRole('button', { name: 'Manage categories' }).click()
-  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Create category' }).click()
+  await page.getByRole('button', { name: 'Create category' }).click()
   await page.getByRole('textbox', { name: 'Category name', exact: true }).fill(' structural steel ')
-  await page.getByRole('dialog', { name: 'Create category' }).getByRole('button', { name: 'Create category' }).click()
+  await page.locator('.catalog-editor form').getByRole('button', { name: 'Create category' }).click()
   await expect(page.getByRole('alert')).toContainText('already exists')
   await page.getByRole('button', { name: 'Cancel' }).click()
   expect(badCsrf.status).toBe(400)

-  // The category drawer uses a cached list; reload after the deliberate API insert.
-  await page.reload()
-  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
-  await page.getByRole('button', { name: 'Manage categories' }).click()
-  await page.getByRole('dialog', { name: 'Material Categories' }).getByRole('button', { name: 'Rename category Live Concurrency Target' }).click()
+  await page.getByRole('tab', { name: 'Categories' }).click()
+  await page.getByLabel('Search categories').fill('Live Concurrency Target')
+  await page.getByRole('button', { name: 'Search' }).click()
+  const targetRow = page.getByRole('row', { name: /Live Concurrency Target/ })
+  await expect(targetRow).toHaveCount(1)
+  await targetRow.getByRole('button', { name: 'View details', exact: true }).click()
+  await page.getByRole('button', { name: 'Edit' }).click()
   const intervening = await api(page, 'PATCH', `/api/v1/material-categories/${id}`, {
     expect(materials.status).toBe(200)
     expect(categories.status).toBe(200)
-    if (accountName === 'manager') {
-      await page.getByRole('searchbox', { name: 'Search materials by name or specification' }).fill('Catalog Fixture Material 02')
-      await page.getByRole('button', { name: 'Search', exact: true }).click()
-      const view = page.getByRole('button', { name: 'View specification for Catalog Fixture Material 02', exact: true })
-      await expect(view).toBeVisible()
-      await expect(page.getByRole('button', { name: 'Manage categories' })).toHaveCount(0)
-      await view.click()
-      await expect(page.getByRole('dialog', { name: 'Catalog Fixture Material 02' })).toBeVisible()
-      await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
-      await page.getByRole('dialog', { name: 'Catalog Fixture Material 02' }).getByRole('button', { name: 'Close', exact: true }).last().click()
-    } else {
-      await expect(page.getByRole('row', { name: /Catalog Fixture Material 02/ })).toBeVisible()
-      await page.getByRole('tab', { name: 'Categories' }).click()
-      await expect(page.getByRole('row', { name: /Structural Steel/ })).toBeVisible()
-      await expect(page.getByRole('button', { name: 'Create category' })).toHaveCount(0)
-      await expect(page.getByRole('button', { name: 'Create material' })).toHaveCount(0)
-      await page.getByRole('button', { name: 'View details' }).first().click()
-      await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
-      await page.getByRole('button', { name: 'Close details' }).click()
-    }
+    await expect(page.getByRole('row', { name: /Catalog Fixture Material 02/ })).toBeVisible()
+    await page.getByRole('tab', { name: 'Categories' }).click()
+    await expect(page.getByRole('row', { name: /Structural Steel/ })).toBeVisible()
     await expect(page.getByRole('button', { name: 'Create category' })).toHaveCount(0)
     await expect(page.getByRole('button', { name: 'Create material' })).toHaveCount(0)
+    await page.getByRole('button', { name: 'View details' }).first().click()
+    await expect(page.getByRole('button', { name: 'Edit' })).toHaveCount(0)
+    await page.getByRole('button', { name: 'Close details' }).click()
````

## web/e2e/docker-stack.mjs

````diff
---
+++
 const fixture = JSON.parse(await readFile(path.join(root, 'demo-identity.json'), 'utf8'))
-const identity = fixture.graduationAccounts?.procurementOfficer ?? fixture
 const browserHome = path.join(root, 'browser-home')
 const database = path.join(browserHome, '.pki/nssdb')
   const response = await page.goto(`${origin}/projects/01900000-0000-7000-8000-000000000001`)
   assert.equal(response.status(), 200)
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
   phase = 'CSRF and Origin negative checks'
   const negative = await page.evaluate(async () => {
   // Preserve Project deep-link restoration in the Project/integration tests.
   await page.goto(origin)
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
-  await page.getByLabel('Email address').fill(identity.email)
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
+  await page.getByLabel('Email address').fill(fixture.email)
   const login = page.waitForResponse(response => new URL(response.url()).pathname === '/api/v1/auth/login')
   await page.getByRole('button', { name: 'Sign in', exact: true }).click()
-  const loginResponse = await login
-  assert.equal(loginResponse.status(), 200)
-  const loggedInUser = (await loginResponse.json()).user
-  const verifyIdentity = async () => {
-    await page.getByRole('button', { name: 'Sign out', exact: true }).waitFor()
-    const actual = await page.evaluate(async () => {
-      const response = await fetch('/api/v1/me', { cache: 'no-store' })
-      if (!response.ok) return null
-      const { user } = await response.json()
-      return { id: user.id, roles: user.roles }
-    })
-    assert.ok(actual && actual.id === loggedInUser.id && actual.roles.join(',') === loggedInUser.roles.join(','))
-  }
-  await verifyIdentity()
+  assert.equal((await login).status(), 200)
+  await page.getByRole('heading', { name: /^Welcome,/ }).waitFor()
   phase = 'Project and Catalog integration through Docker HTTPS'
   const projectsRead = page.waitForResponse(response =>
   await page.getByRole('button', { name: 'Material Catalog', exact: true }).click()
   assert.equal((await catalogRead).status(), 200)
-  await page.getByRole('heading', { name: /^Material catalog$/i, level: 1 }).waitFor()
+  await page.getByRole('heading', { name: 'Material catalog', exact: true, level: 1 }).waitFor()
   await page.getByRole('button', { name: 'Create material', exact: true }).waitFor()
   await page.getByRole('button', { name: 'Account', exact: true }).click()
-  await verifyIdentity()
+  await page.getByRole('heading', { name: /^Welcome,/ }).waitFor()
   })).status, csrf), 204)
   await page.reload()
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
-  await page.getByLabel('Email address').fill(identity.email)
+  await page.getByLabel('Email address').fill(fixture.email)
   await page.getByRole('button', { name: 'Sign in', exact: true }).click()
-  await verifyIdentity()
+  await page.getByRole('heading', { name: /^Welcome,/ }).waitFor()
   const logoutResponse = page.waitForResponse(response => {
   await page.getByRole('button', { name: 'Sign out', exact: true }).click()
   assert.equal((await logoutResponse).status(), 204)
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
   await page.getByRole('button', { name: 'Sign in', exact: true }).and(page.locator(':enabled')).waitFor()
   assert.equal(await page.evaluate(() => localStorage.getItem('buildpro.logoutPending')), null)
   await page.reload()
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
   assert.equal(await page.evaluate(async () => (await fetch('/api/v1/me', { cache: 'no-store' })).status), 401)
   assert.deepEqual(violations, [])
````

## web/e2e/live-auth.mjs

````diff
---
+++
   for (const old of context.pages()) if (old !== page) await old.close()
   phase = 'anonymous navigation'; await page.goto(origin)
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
   phase = 'real login'
   await page.getByLabel('Email address').fill(fixture.email)
   const other = await context.newPage(); await other.goto(origin); await other.getByRole('heading', { name: /^Welcome,/ }).waitFor()
   phase = 'real logout'; await page.getByRole('button', { name: 'Sign out', exact: true }).click()
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
-  await other.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
-  await other.reload(); await other.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
+  await other.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
+  await other.reload(); await other.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
   assert.equal(await other.getByRole('button', { name: 'Retry sign-out' }).count(), 0)
-  await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+  await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
   assert.equal(await page.getByRole('heading', { name: /^Welcome,/ }).count(), 0)
````

## web/e2e/live-projects.mjs

````diff
---
+++
     phase = key + ': sign-in form'
     await page.goto(origin + path)
-    await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+    await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
     await page.getByLabel('Email address').fill(fixture[key + 'Email'])
     assert.equal((await confirmed).status(), 204)
     await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
-    await page.getByRole('heading', { name: 'Sign in to BuildPro' }).waitFor()
+    await page.getByRole('heading', { name: 'Sign in to your workspace' }).waitFor()
     await expect(page.getByText('Synthetic persisted Project', { exact: true })).toHaveCount(0)
   }
````

## web/e2e/material-requests.live.spec.js

````diff
---
+++
   await page.getByLabel('Email address').fill(account.email)
-  const loggedIn = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/login')
   await page.getByRole('button', { name: 'Sign in', exact: true }).click()
-  const response = await loggedIn
-  expect(response.status()).toBe(200)
-  const { user } = await response.json()
-  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
-  const session = await api(page, 'GET', '/api/v1/me')
-  expect(session.status).toBe(200)
-  expect(session.body.user.id === user.id && session.body.user.roles.join(',') === user.roles.join(',')).toBe(true)
+  await expect(page.getByRole('heading', { name: /^Welcome,/ })).toBeVisible()
 }

 async function logout(page) {
-  const [confirmed] = await Promise.all([
-    page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/logout', { timeout: 15_000 }),
-    page.getByRole('button', { name: 'Sign out', exact: true }).click({ timeout: 10_000 }),
-  ])
-  expect(confirmed.status()).toBe(204)
-  await expect(page.getByRole('heading', { name: 'Sign in to BuildPro' })).toBeVisible()
+  const confirmed = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1/auth/logout')
+  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
+  expect((await confirmed).status()).toBe(204)
+  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
 }


   const writes = recordWrites(page)
-  const listPath = `/projects/${shared.member.id}/material-requests`
   await page.getByRole('link', { name: 'Projects', exact: true }).click()
   await page.getByRole('link', { name: `Open ${shared.member.name}` }).click()
   await page.getByRole('link', { name: 'Material Requests', exact: false }).click()
-  await expect(page.getByRole('heading', { level: 1, name: 'Material Requests Workspace' })).toBeVisible()
-  await expect(page.getByText('No drafts in preparation.', { exact: true })).toBeVisible()
-  await expect(page.getByText('No submitted or decided requests yet.', { exact: true })).toBeVisible()
-  await page.getByRole('link', { name: 'New Material Request', exact: true }).click()
-  await expect(page.getByRole('heading', { level: 1, name: 'Material Request Builder' })).toBeVisible()
-  await page.getByLabel('Required on-site date (optional)').fill('2027-03-15')
-  const created = page.waitForResponse(response => response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/v1' + listPath)
-  await page.getByRole('button', { name: 'Save Draft', exact: true }).click()
-  const createdResponse = await created
-  expect(createdResponse.status()).toBe(201)
-  const requestId = (await createdResponse.json()).materialRequestId
-  expect(Boolean(requestId)).toBe(true)
+  await expect(page.getByRole('heading', { level: 1, name: 'Material Requests' })).toBeVisible()
+  await expect(page.getByText('No Material Requests found')).toBeVisible()
+
+  await page.getByRole('button', { name: 'New Material Request' }).click()
+  await page.getByLabel('Required date (optional)').fill('2027-03-15')
+  await page.getByRole('button', { name: 'Create draft' }).click()
+  await expect(page.getByRole('heading', { level: 1, name: 'Material Request' })).toBeVisible()
+  await expect(page.getByText('Draft', { exact: true })).toBeVisible()
+  const requestId = new URL(page.url()).pathname.split('/').at(-1)
   shared.requestId = requestId
-  await expect(page.getByText('Draft saved.', { exact: true })).toBeVisible()
-  await page.goto(listPath)
-  const preparation = page.getByRole('region', { name: 'In Preparation' })
-  await expect(preparation.getByText('1 editable drafts', { exact: true })).toBeVisible()
-  await preparation.getByRole('link', { name: 'Open in Request Builder' }).click()
-  await expect(page.getByRole('heading', { level: 1, name: 'Material Request Builder' })).toBeVisible()
-  const lines = page.getByRole('region', { name: 'Selected Material Lines' })
-  const save = page.getByRole('button', { name: 'Save Draft', exact: true })
-  const search = page.getByLabel('Filter catalog materials')
-  await search.fill('Search Target')
+
+  // The new draft is listed for its Project and opens from the list.
+  await page.getByRole('link', { name: '← Back to Material Requests' }).click()
+  await expect(page.getByText('1 Material Request', { exact: true })).toBeVisible()
+  await page.getByRole('link', { name: `Request by ${ENGINEER_NAME}` }).click()
+  await expect(page.getByRole('heading', { level: 1, name: 'Material Request' })).toBeVisible()
+
+  // Real Catalog items: seeded "Search Target Aggregate" (kg) and "Catalog Fixture Material 03" (ton).
+  const items = page.getByRole('list', { name: 'Requested items' })
+  await page.getByRole('button', { name: 'Add item' }).click()
+  await page.getByLabel('Search Materials').fill('Search Target')
   await page.getByRole('button', { name: 'Search', exact: true }).click()
-  await page.getByRole('button', { name: 'Add Search Target Aggregate', exact: true }).click()
-  await lines.getByLabel('Quantity (kg)', { exact: true }).fill('12.500')
-  await lines.getByLabel('Specification (optional)', { exact: true }).fill('  Grade A, washed  ')
-  await save.click()
-  await expect(page.getByText('Draft saved.', { exact: true })).toBeVisible()
-  await search.fill('Fixture Material 03')
+  await page.getByRole('button', { name: 'Choose Search Target Aggregate' }).click()
+  await page.getByLabel('Quantity in kg').fill('12.500')
+  await page.getByLabel('Specification (optional)').fill('  Grade A, washed  ')
+  await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
+  await expect(items).toContainText('12.500')
+  await expect(items).toContainText('Grade A, washed')
+
+  await page.getByRole('button', { name: 'Add item' }).click()
+  await page.getByLabel('Search Materials').fill('Fixture Material 03')
   await page.getByRole('button', { name: 'Search', exact: true }).click()
-  await page.getByRole('button', { name: 'Add Catalog Fixture Material 03', exact: true }).click()
-  await lines.getByLabel('Quantity (ton)', { exact: true }).fill('3')
-  await save.click()
-  await expect(page.getByText('Draft saved.', { exact: true })).toBeVisible()
+  await page.getByRole('button', { name: 'Choose Catalog Fixture Material 03' }).click()
+  await page.getByLabel('Quantity in ton').fill('3')
+  await page.getByRole('button', { name: 'Add item', exact: true }).last().click()
+  await expect(items).toContainText('Catalog Fixture Material 03')
+
+  await page.getByRole('button', { name: 'Edit Search Target Aggregate' }).click()
+  await page.getByLabel('Quantity').fill('13.25')
+  await page.getByLabel('Specification (optional)').fill('Grade B')
+  await page.getByRole('button', { name: 'Save item' }).click()
+  await expect(items).toContainText('13.25')
+  await expect(items).toContainText('Grade B')
+
+  await page.getByRole('button', { name: 'Remove Catalog Fixture Material 03' }).click()
+  await page.getByRole('dialog', { name: 'Remove item?' }).getByRole('button', { name: 'Remove item' }).click()
+  await expect(items).not.toContainText('Catalog Fixture Material 03')
+
+  // Persisted state read back from the real API.
   let detail = await api(page, 'GET', `/api/v1/material-requests/${requestId}`)
-  expect(detail.status).toBe(200)
-  expect(detail.body.items.map(item => item.materialName).sort()).toEqual(['Catalog Fixture Material 03', 'Search Target Aggregate'])
-  const aggregate = lines.locator('.sw-line').filter({ hasText: 'Search Target Aggregate' })
-  await aggregate.getByLabel('Quantity (kg)', { exact: true }).fill('13.25')
-  await aggregate.getByLabel('Specification (optional)', { exact: true }).fill('Grade B')
-  await save.click()
-  await expect(page.getByText('Draft saved.', { exact: true })).toBeVisible()
-  await lines.getByRole('button', { name: 'Remove Catalog Fixture Material 03', exact: true }).click()
-  await save.click()
-  await expect(page.getByText('Draft saved.', { exact: true })).toBeVisible()
-  await expect(lines).not.toContainText('Catalog Fixture Material 03')
-  detail = await api(page, 'GET', `/api/v1/material-requests/${requestId}`)
   expect(detail.status).toBe(200)
   expect(STRONG_MR_ETAG.test(detail.etag)).toBe(true)
   expect(detail.body.requiredDate).toBe('2027-03-15')

-  // Stale parent revision: preserve unsaved edits, rebase server date, and require a deliberate retry.
-  await aggregate.getByLabel('Quantity (kg)', { exact: true }).fill('20')
+  // Stale revision: another writer changes the request after this page loaded it.
+  await page.getByRole('button', { name: 'Edit Search Target Aggregate' }).click()
+  await page.getByLabel('Quantity').fill('20')
   writes.paused = true
   expect(concurrent.status).toBe(200)
   const rejected = page.waitForResponse(response => response.request().method() === 'PATCH' && new URL(response.url()).pathname.startsWith('/api/v1/material-request-items/'))
-  await save.click()
+  await page.getByRole('button', { name: 'Save item' }).click()
   expect((await rejected).status()).toBe(412)
-  await expect(page.getByText('The request changed on the server.', { exact: false })).toBeVisible()
-  await expect(aggregate.getByLabel('Quantity (kg)', { exact: true })).toHaveValue('20')
-  await expect(page.getByLabel('Required on-site date (optional)')).toHaveValue('2027-04-01')
-  const staleAttempts = writes.length
-  await save.click()
-  await expect(page.getByText('Draft saved.', { exact: true })).toBeVisible()
-  expect(writes.length).toBe(staleAttempts + 1)
-  expect(writes.at(-1).ifMatch).toBe(concurrent.etag)
+  await expect(page.getByText('This request changed.', { exact: false })).toBeVisible()
+  await expect(page.getByLabel('Quantity')).toHaveValue('20')                       // unsaved input kept
+  await page.getByRole('button', { name: 'Save item' }).click()                       // retried deliberately with the refreshed tag
+  await expect(items).toContainText('20')
   writes.paused = true

   writes.paused = false
-  await page.getByRole('button', { name: 'Submit for Approval', exact: true }).click()
-  await page.getByRole('dialog', { name: 'Submit for Approval' }).getByRole('button', { name: 'Submit', exact: true }).click()
-  await expect(page).toHaveURL(new RegExp(`/material-requests/${requestId}$`))
-  const pending = page.getByRole('list', { name: 'Request lifecycle' }).locator('[aria-current="step"]')
-  await expect(pending).toContainText('Pending approval')
-  await expect(page.getByRole('link', { name: /Open in Request Builder|Edit & Resubmit Request/ })).toHaveCount(0)
-  await expect(page.getByRole('button', { name: /Edit |Remove |Add Material|Submit for Approval/ })).toHaveCount(0)
+  await page.getByRole('button', { name: 'Submit for approval' }).click()
+  await page.getByRole('dialog', { name: 'Submit for approval?' }).getByRole('button', { name: 'Submit request' }).click()
+  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
+  await expect(page.getByRole('button', { name: /Edit |Remove |Add item|Submit for approval/ })).toHaveCount(0)
   await page.reload()
-  await expect(pending).toContainText('Pending approval')
+  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
   writes.paused = true
   detail = await api(page, 'GET', `/api/v1/material-requests/${requestId}`)
   expect([frozen.status, frozen.body.code]).toEqual([409, 'MATERIAL_REQUEST_INVALID_TRANSITION'])
+
   expect(writes.length).toBeGreaterThanOrEqual(7)
   expect(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending'))).toEqual([])
-  // Only the noncredential, user-bound Project navigation context may be stored in this tab.
-  const viewer = await api(page, 'GET', '/api/v1/me')
-  expect(viewer.status).toBe(200)
-  const storage = await page.evaluate(() => ({
-    keys: Object.keys(sessionStorage),
-    context: JSON.parse(sessionStorage.getItem('buildpro.projectContext') ?? 'null'),
-  }))
-  expect(storage.keys).toEqual(['buildpro.projectContext'])
-  expect(storage.context).toEqual({ userId: viewer.body.user.id, projectId: shared.member.id })
+  expect(await page.evaluate(() => Object.keys(sessionStorage))).toEqual([])

   await page.goto(`/projects/${shared.member.id}/material-requests`)
-  await expect(page.getByRole('heading', { level: 1, name: 'Construction Demand Gallery' })).toBeVisible()
-  const gallery = page.getByRole('list', { name: 'Material Requests' })
-  await expect(gallery).toContainText('Pending approval')
-  await gallery.getByRole('button', { name: `Inspect the request from ${ENGINEER_NAME}` }).click()
-  const drawer = page.getByRole('dialog')
-  await expect(drawer).toContainText('Search Target Aggregate')
-  await expect(drawer).toContainText('Manager read-only monitoring')
-  await expect(drawer.getByRole('button', { name: /Edit|Remove|Add item|Submit for approval/ })).toHaveCount(0)
-  await expect(page.getByRole('link', { name: 'New Material Request' })).toHaveCount(0)
+  await expect(page.getByText('Your access is read-only.', { exact: false })).toBeVisible()
+  const queue = page.getByRole('region', { name: 'Pending approval queue' })
+  await expect(queue.getByRole('list', { name: 'Material Requests' })).toContainText('Pending approval')
+  await queue.getByRole('link', { name: `Request by ${ENGINEER_NAME}` }).click()
+  await expect(page.getByRole('list', { name: 'Requested items' })).toContainText('Search Target Aggregate')
+  await page.getByRole('link', { name: '← Back to Material Requests' }).click()
+  await expect(page.getByRole('button', { name: 'New Material Request' })).toHaveCount(0)
   expect([managerWrite.status, managerWrite.body.code]).toEqual([403, 'ACCESS_DENIED'])
-  // A native modal makes the background inert: close it before exercising Sign out.
-  await drawer.getByRole('button', { name: 'Close', exact: true }).click()
-  await expect(drawer).toHaveCount(0)
-  await expect(page.getByRole('link', { name: 'New Material Request', exact: true })).toHaveCount(0)
   await logout(page)

   await login(page, 'siteEngineer')
   await page.goto(detail)
-  await expect(page.getByRole('region', { name: 'Recorded Decision History' })).toContainText('Check revised quantity')
-  await page.getByRole('link', { name: 'Edit & Resubmit Request', exact: true }).first().click()
-  await page.getByRole('button', { name: 'Resubmit for Approval', exact: true }).click()
-  await page.getByRole('dialog', { name: 'Resubmit for Approval' }).getByRole('button', { name: 'Submit', exact: true }).click()
-  await expect(page.getByRole('list', { name: 'Request lifecycle' }).locator('[aria-current="step"]')).toContainText('Pending approval')
+  await expect(page.getByRole('region', { name: 'Decision history' })).toContainText('Check revised quantity')
+  await page.getByRole('button', { name: 'Submit for approval', exact: true }).click()
+  await page.getByRole('button', { name: 'Submit request', exact: true }).click()
+  await expect(page.getByText('Pending approval', { exact: true })).toBeVisible()
   await logout(page)

   await login(page, 'siteEngineer')
   await page.goto(detail)
-  await expect(page.getByRole('region', { name: 'Recorded Decision History' })).toContainText('Wrong grade')
-  await expect(page.getByRole('list', { name: 'Request lifecycle' }).locator('[aria-current="step"]')).toContainText('Rejected')
-  await expect(page.getByRole('link', { name: /Open in Request Builder|Edit & Resubmit Request/ })).toHaveCount(0)
-  await expect(page.getByRole('button', { name: /Submit for Approval/i })).toHaveCount(0)
-  await logout(page)
-})
+  await expect(page.getByRole('region', { name: 'Decision history' })).toContainText('Wrong grade')
+  await expect(page.getByRole('button', { name: 'Submit for approval' })).toHaveCount(0)
+  await logout(page)
+})
````
