// No exception/call-log/attachment forwarding: browser logs may contain credentials.
export default class SafeReporter {
  onTestEnd(test, result) {
    console.log(`${result.status === 'passed' ? 'PASS' : 'FAIL'}: Docker Catalog live scenario ${test.location.line}`)
    if (result.status !== 'passed') {
      const lines = new Set()
      for (const error of result.errors ?? []) {
        if (error.location?.file?.endsWith('/catalog.live.spec.js') && Number.isInteger(error.location.line)) lines.add(error.location.line)
        for (const match of (error.stack ?? '').matchAll(/catalog\.live\.spec\.js:(\d{1,4}):\d+/gu)) lines.add(Number(match[1]))
      }
      console.log(`DETAIL: Docker Catalog failure scenario=${test.location.line}; assertion-lines=${[...lines].filter(line => line > 0 && line < 10000).sort((a, b) => a - b).join(',') || 'unavailable'}`)
    }
  }
  onError() { console.error('FAIL: Docker Catalog harness error; private diagnostics suppressed.') }
  onEnd(result) { console.log(`Docker Catalog live conclusion: ${result.status}`) }
}
