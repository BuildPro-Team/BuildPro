// No exception/call-log/attachment forwarding: browser logs may contain credentials.
export default class SafeReporter {
  onTestEnd(test, result) { console.log(`${result.status === 'passed' ? 'PASS' : 'FAIL'}: Docker Catalog live scenario ${test.location.line}`) }
  onError() { console.error('FAIL: Docker Catalog harness error; private diagnostics suppressed.') }
  onEnd(result) { console.log(`Docker Catalog live conclusion: ${result.status}`) }
}
