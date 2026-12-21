import { expect, test } from '@playwright/test'
import { createServer } from 'vite'

const resource = '019a2f32-1234-7000-8000-000000000020'
const project = '019a2f32-1234-7000-8000-000000000010'
const actor = '019a2f32-1234-7000-8000-000000000001'
const tags = ['A', 'E', 'I'].map(letter => '"mr-v1.' + letter.repeat(43) + '"')
const detail = (materialRequestId, status, value = '1.000') => ({
  materialRequestId, projectId: project, requestedByUserId: actor, requestedByName: 'Fixture requester',
  status, requiredDate: null, createdAt: '2026-11-19T08:00:00Z',
  items: [{ materialRequestItemId: resource, materialId: project, materialName: 'Fixture cement', requestedQuantity: value, unit: 'bag', specification: null }],
})
const respond = (route, status, json, etag) => route.fulfill({ status, json, headers: etag ? { ETag: etag } : {} })

let server, origin
test.beforeAll(async () => {
  server = await createServer({
    configLoader: 'runner',
    logLevel: 'error',
    server: { host: '127.0.0.1', port: 0, hmr: false },
  })
  await server.listen()
  origin = 'http://127.0.0.1:' + server.httpServer.address().port
})
test.afterAll(async () => { await server?.close() })

async function mount(page, handler, history = false) {
  await page.route('**/approval-panels-test*', async route => {
    const body = await server.transformIndexHtml('/approval-panels-test',
      '<!doctype html><html lang="en"><head><title>Approval panels test</title></head><body><div id="root"></div><script type="module" src="/e2e/approval-panels.fixture.jsx"></script></body></html>')
    await route.fulfill({ contentType: 'text/html', body })
  })
  await page.route('**/api/v1/**', route => {
    const pathname = new URL(route.request().url()).pathname
    if (pathname.endsWith('/csrf')) return respond(route, 200, { requestToken: 'fixture-binding' })
    if (pathname.endsWith('/auth/logout')) return route.fulfill({ status: 204 })
    return handler(route)
  })
  await page.goto(origin + '/approval-panels-test' + (history ? '?history' : ''))
}

test('Manager validates by keyboard and reviews fresh detail before a deliberate retry', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 900 })
  const writes = []
  let reads = 0
  await mount(page, route => {
    const request = route.request()
    if (request.method() === 'GET') {
      const revision = reads++
      return respond(route, 200, detail(resource, 'PENDING_APPROVAL', revision ? '2.000' : '1.000'), tags[revision])
    }
    writes.push([request.headers()['if-match'], request.postDataJSON()])
    return writes.length === 1 ? respond(route, 412, { code: 'MATERIAL_REQUEST_VERSION_CONFLICT' })
      : respond(route, 200, detail(resource, 'REJECTED'), tags[2])
  })
  const reject = page.getByRole('radio', { name: 'Reject' })
  await reject.focus()
  await reject.press('Space')
  await page.getByRole('button', { name: 'Submit decision', exact: true }).press('Enter')
  await expect(page.getByRole('alert')).toHaveText('Enter a reason for this decision.')
  const reason = page.getByRole('textbox', { name: 'Reason' })
  await expect(reason).toBeFocused()
  expect(writes).toEqual([])
  await reason.fill('  Review the grade 🌍  ')
  await page.getByRole('button', { name: 'Submit decision', exact: true }).click()
  await expect(page.getByText('Fixture cement · 2.000 bag')).toBeVisible()
  await expect(reason).toHaveValue('  Review the grade 🌍  ')
  expect(writes).toEqual([[tags[0], { comments: 'Review the grade 🌍' }]])
  await page.getByRole('button', { name: 'Submit decision again' }).click()
  await expect(page.getByText('Current status Rejected')).toBeVisible()
  await expect(reason).toHaveCount(0)
  expect(writes).toEqual([[tags[0], { comments: 'Review the grade 🌍' }], [tags[1], { comments: 'Review the grade 🌍' }]])
})

test('a stale revision cannot be retried when reload returns the same tag, and denial clears the draft', async ({ page }) => {
  let reads = 0
  let writes = 0
  await mount(page, route => {
    if (route.request().method() !== 'GET') {
      writes++
      return respond(route, 412, { code: 'MATERIAL_REQUEST_VERSION_CONFLICT' })
    }
    return ++reads === 3 ? respond(route, 404, { code: 'RESOURCE_NOT_FOUND' })
      : respond(route, 200, detail(resource, 'PENDING_APPROVAL'), tags[0])
  })
  await page.getByRole('textbox').fill('Private draft')
  await page.getByRole('button', { name: 'Submit decision', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Submit decision again' })).toBeDisabled()
  await page.getByRole('button', { name: 'Reload latest data' }).click()
  await expect(page.getByRole('alert')).toContainText('unavailable')
  await expect(page.getByRole('textbox')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Reload latest data' })).toHaveCount(0)
  expect(writes).toBe(1)
})

test('requester pages history and loses earlier data immediately when access is revoked', async ({ page }) => {
  const numbers = []
  await mount(page, route => {
    const number = Number(new URL(route.request().url()).searchParams.get('page'))
    numbers.push(number)
    if (numbers.length === 3) return respond(route, 404, { code: 'RESOURCE_NOT_FOUND' })
    return respond(route, 200, {
      data: Array.from({ length: number === 1 ? 25 : 1 }, (_, index) => ({
        materialRequestDecisionId: '019a2f32-1234-7000-8000-' + String(number * 100 + index).padStart(12, '0'),
        materialRequestId: resource, decidedByUserId: actor, decision: 'MODIFICATION_REQUESTED',
        comments: number === 2 ? '<b>Earlier reason</b>' : null, decidedAt: '2026-11-23T12:00:00Z',
      })),
      page: { number, size: 25, totalItems: 26, totalPages: 2 },
    })
  }, true)
  await page.getByRole('navigation', { name: 'Decision history pagination' }).getByRole('button', { name: 'Next' }).click()
  await expect(page.getByText('<b>Earlier reason</b>', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Refresh decision history' }).click()
  await expect(page.getByRole('alert')).toContainText('outside your access')
  await expect(page.getByText('Earlier reason')).toHaveCount(0)
  await expect(page.getByRole('navigation')).toHaveCount(0)
  expect(numbers).toEqual([1, 2, 2])
})

test('logout removes a pending decision and its eventual response cannot remount the view', async ({ page }) => {
  let release
  let started = false
  const held = new Promise(resolve => { release = resolve })
  await mount(page, async route => {
    if (route.request().method() === 'GET') return respond(route, 200, detail(resource, 'PENDING_APPROVAL'), tags[0])
    started = true
    await held
    await respond(route, 200, detail(resource, 'APPROVED'), tags[1]).catch(() => {})
  })
  try {
    await page.getByRole('textbox').fill('Private draft')
    await page.getByRole('button', { name: 'Submit decision', exact: true }).click()
    await expect.poll(() => started).toBe(true)
    await expect(page.getByRole('button', { name: 'Submitting…' })).toBeDisabled()
    await page.getByRole('button', { name: 'Sign out' }).click()
    await expect(page.getByRole('heading', { name: 'Signed out' })).toBeVisible()
    release()
    await expect(page.getByRole('textbox')).toHaveCount(0)
    await expect(page.getByText('Current status Approved')).toHaveCount(0)
  } finally {
    release()
  }
})

test('changing the request cancels a pending detail read and ignores its late result', async ({ page }) => {
  let release
  let started = false
  const held = new Promise(resolve => { release = resolve })
  await mount(page, async route => {
    const selected = new URL(route.request().url()).pathname.split('/').at(-1)
    if (selected !== resource) return respond(route, 200, detail(selected, 'APPROVED'), tags[1])
    started = true
    await held
    await respond(route, 200, detail(resource, 'PENDING_APPROVAL'), tags[0]).catch(() => {})
  })
  try {
    await expect.poll(() => started).toBe(true)
    await page.getByRole('button', { name: 'Open another request' }).click()
    await expect(page.getByText('Current status Approved')).toBeVisible()
    release()
    await expect(page.getByRole('textbox')).toHaveCount(0)
    await expect(page.getByText('Current status Pending approval')).toHaveCount(0)
  } finally {
    release()
  }
})
