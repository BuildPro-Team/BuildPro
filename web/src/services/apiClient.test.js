import assert from 'node:assert/strict'
import test from 'node:test'
import { buildApiUrl, normalizeApiBaseUrl } from './apiClient.js'

test('normalizes the configured API base URL', () => {
  assert.equal(normalizeApiBaseUrl(' http://localhost:5090/// '), 'http://localhost:5090')
})

test('builds the versioned health endpoint without duplicate slashes', () => {
  assert.equal(
    buildApiUrl('api/v1/health', 'http://localhost:5090/'),
    'http://localhost:5090/api/v1/health',
  )
})

test('retains the same-origin root after normalizing a Docker public base path', () => {
  assert.equal(buildApiUrl('/api/v1/health', normalizeApiBaseUrl('/')), '/api/v1/health')
})
