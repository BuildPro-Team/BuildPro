import assert from 'node:assert/strict'
import { test } from 'node:test'
import { validDockerFixture } from './docker-fixture-contract.js'
test('Docker browser adapter requires matching project/database/run and exact HTTPS origin', () => {
  const fixture = { dockerDatabase: 'buildpro_test_docker_abcdef123456', dockerProject: 'buildpro-docker-abcdef123456', integrationRun: '123-1' }
  const env = { GITHUB_ACTIONS: 'true', BUILDPRO_LIVE_KIND: 'docker-step23', GITHUB_RUN_ID: '123', GITHUB_RUN_ATTEMPT: '1', BUILDPRO_LIVE_WEB_ORIGIN: 'https://localhost:8443' }
  assert.equal(validDockerFixture(fixture, env), true)
  for (const key of Object.keys(env)) assert.equal(validDockerFixture(fixture, { ...env, [key]: 'wrong' }), false)
  for (const key of Object.keys(fixture)) assert.equal(validDockerFixture({ ...fixture, [key]: 'wrong' }, env), false)
  assert.equal(validDockerFixture({ ...fixture, disposableDatabase: 'buildpro_test_clients18' }, env), false)
})
