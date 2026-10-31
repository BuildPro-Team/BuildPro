export function validDockerFixture(fixture, environment) {
  const match = /^buildpro_test_docker_([a-f0-9]{12})$/u.exec(fixture.dockerDatabase || '')
  return Boolean(match && environment.GITHUB_ACTIONS === 'true'
    && environment.BUILDPRO_LIVE_KIND === 'docker-step23'
    && fixture.dockerProject === `buildpro-docker-${match[1]}`
    && fixture.integrationRun === `${environment.GITHUB_RUN_ID}-${environment.GITHUB_RUN_ATTEMPT}`
    && environment.BUILDPRO_LIVE_WEB_ORIGIN === 'https://localhost:8443'
    && fixture.disposableDatabase === undefined)
}
