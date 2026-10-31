import assert from 'node:assert/strict'
import test from 'node:test'
import SafeReporter from './docker-safe-reporter.js'

test('safe reporter retains only source locations from credential-bearing errors', () => {
  const secret = 'synthetic-do-not-forward-secret'
  const output = []; const original = console.log
  try {
    console.log = value => output.push(value)
    new SafeReporter().onTestEnd({ location: { line: 67 } }, { status: 'failed', errors: [
      { message: secret, stack: `${secret}\n at /private/catalog.live.spec.js:92:18\n${secret}`, location: { file: '/private/catalog.live.spec.js', line: 92 } },
      { message: secret, stack: 'at /private/credentials.js:13:8' },
    ] })
  } finally { console.log = original }
  assert.deepEqual(output, ['FAIL: Docker Catalog live scenario 67', 'DETAIL: Docker Catalog failure scenario=67; assertion-lines=92'])
  assert.equal(output.join('').includes(secret), false)
})
