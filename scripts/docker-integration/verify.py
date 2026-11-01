"""Temporary, exact-source Docker/Web/Android verification. Never a deployment.

All credential-bearing subprocess output stays in memory. Only fixed categories,
counts and the existing native runner's sanitized stream reach CI logs/artifacts.
"""
import base64
import json
import os
from pathlib import Path
import re
import secrets
import signal
import subprocess
import sys
import time

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO/'scripts/docker'))
sys.path.insert(0, str(REPO/'scripts/client-auth-fixture'))
import stack
import ci as docker_ci
import dds_observer
import transport_observer
import guest_observer
from run_android import build_environment, native_diagnostics, redact, run_command

RESULT = REPO/'artifacts/step23-public-result.json'
SOURCES = {'main': 'ffe7b0b09e02ae7852cc63ee9c17a2717273b213',
           'project': 'dd7711b1a4cfbe4a0ed6977d4b7ea4f88096cd24',
           'catalog': '17f00273067866a409f918e6ff18eb20f345f2b5',
           'docker': '84af0ac6f9af428a9359436685c8a1456573a5ec'}
PHASE = 'initialization'


def checkpoint(value):
    global PHASE
    PHASE = value
    print('STEP23: '+value, flush=True)


def authentication_quiescence():
    # Independent scenarios reuse the exact same identity on a real backend.
    # Honor its unchanged five-minute rolling account quota. Do not restart the
    # API to reset the limiter, raise limits or replay failed authentication.
    run_identity()
    deadline = time.monotonic() + 300
    while (remaining := deadline - time.monotonic()) > 0:
        print('STEP23: respecting-default-authentication-window; remaining-seconds='+str(int(remaining)+1), flush=True)
        time.sleep(min(30, remaining))


def record(key, value):
    RESULT.parent.mkdir(mode=0o700, exist_ok=True)
    state = json.loads(RESULT.read_text()) if RESULT.exists() else {'sources': SOURCES, 'gates': {}}
    state['gates'][key] = value
    RESULT.write_text(json.dumps(state, indent=2)+'\n'); RESULT.chmod(0o600)


def run_identity():
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise ValueError('Dedicated disposable GitHub Actions runner required.')
    value = os.environ.get('GITHUB_RUN_ID', '') + '-' + os.environ.get('GITHUB_RUN_ATTEMPT', '')
    if not re.fullmatch(r'[0-9]+-[0-9]+', value):
        raise ValueError('Missing exact CI run identity.')
    return value


def private(path):
    if path.is_symlink() or path.parent.is_symlink() or not path.is_file():
        raise ValueError('Private fixture must be a regular owned file.')
    if path.stat().st_uid != os.getuid() or path.stat().st_mode & 0o077 or path.parent.stat().st_mode & 0o077:
        raise ValueError('Private fixture ownership/permissions failed.')
    return json.loads(path.read_text())


def contract(fixture, values, run):
    suffix = values['BUILDPRO_PROJECT'].removeprefix('buildpro-docker-')
    if not re.fullmatch(r'[a-f0-9]{12}', suffix) or values['BUILDPRO_DATABASE'] != 'buildpro_test_docker_'+suffix:
        raise ValueError('Docker identity mismatch.')
    if (fixture.get('dockerDatabase') != values['BUILDPRO_DATABASE'] or fixture.get('dockerProject') != values['BUILDPRO_PROJECT']
            or fixture.get('integrationRun') != run or 'disposableDatabase' in fixture):
        raise ValueError('Fixture does not belong to this exact Docker/CI identity.')
    if values['BUILDPRO_BIND_ADDRESS'] != '127.0.0.1' or values['BUILDPRO_HTTPS_PORT'] != '8443':
        raise ValueError('Only the exact owned loopback HTTPS entry is accepted.')


def compose(*args, capture=False, timeout=600):
    values = stack.settings()
    return stack.run(['docker', 'compose', '--env-file', stack.PRIVATE/'.env', '-f', REPO/'compose.yaml',
                      '-f', stack.PRIVATE/'integration-compose.json', '--project-name', values['BUILDPRO_PROJECT'], *args],
                     capture=capture, env=stack.docker_env(), timeout=timeout)


def sql(statement, database=None):
    values = stack.settings()
    return stack.compose('exec', '-T', 'postgres', 'psql', '-XAt', '-v', 'ON_ERROR_STOP=1',
                         '-U', values['BUILDPRO_BOOTSTRAP_USER'], '-d', database or values['BUILDPRO_DATABASE'],
                         '-c', statement, capture=True).strip()


def database_proof():
    stack.check_local_engine(); stack.ownership()
    values = stack.settings()
    database = values['BUILDPRO_DATABASE']; owner = values['BUILDPRO_DATABASE_USER']
    if not re.fullmatch(r'buildpro_test_docker_[a-f0-9]{12}', database) or not re.fullmatch(r'buildpro_[a-f0-9]{12}', owner):
        raise ValueError('Unsafe database identifiers.')
    if sql("SELECT pg_get_userbyid(datdba)='"+owner+"' AND current_setting('data_directory')='/var/lib/postgresql/18/docker' AND current_setting('server_version_num')::int/10000=18 FROM pg_database WHERE datname=current_database()") != 't':
        raise ValueError('Actual PostgreSQL owner/version/data-directory proof failed.')
    return values


def runtime_proof():
    values = database_proof(); stack.operation('status')
    if sql("SELECT count(*) FROM \"__EFMigrationsHistory\"") != '5':
        raise ValueError('Combined migration history mismatch.')
    if sql("SELECT to_regclass('projects') IS NOT NULL AND to_regclass('project_members') IS NOT NULL AND to_regclass('materials') IS NOT NULL AND to_regclass('material_categories') IS NOT NULL") != 't':
        raise ValueError('Combined schema is absent.')
    api = stack.compose('ps', '-q', 'api', capture=True).strip()
    info = json.loads(stack.run(['docker', 'inspect', api], capture=True))[0]
    if info['Config']['Labels'].get('com.docker.compose.project') != values['BUILDPRO_PROJECT']:
        raise ValueError('API container is outside the owned Docker project.')
    mounts = [x for x in info['Mounts'] if x['Destination'] == '/app/appsettings.Production.json']
    if len(mounts) != 1 or Path(mounts[0]['Source']).resolve() != (stack.PRIVATE/'api-configuration.json').resolve():
        raise ValueError('API configuration mount identity failed.')
    actual = json.loads((stack.PRIVATE/'api-configuration.json').read_text())['ConnectionStrings']['BuildPro']
    expected = json.loads((stack.PRIVATE/'operator-configuration.json').read_text())['RuntimeConnection']
    if actual != expected or ('Database='+values['BUILDPRO_DATABASE']+';') not in actual:
        raise ValueError('API/runtime database identity mismatch.')
    stack.run(['openssl', 'verify', '-CAfile', stack.PRIVATE/'ca.crt', '-purpose', 'sslserver',
               '-verify_ip', '10.0.2.2', stack.PRIVATE/'server.crt'], quiet=True)
    stack.health()
    images = []
    for service in ('postgres', 'api', 'web'):
        container = stack.compose('ps', '-q', service, capture=True).strip()
        inspected = json.loads(stack.run(['docker', 'inspect', container], capture=True))[0]
        images.append({'service': service, 'containerId': inspected['Id'], 'imageId': inspected['Image'],
                       'health': inspected['State'].get('Health', {}).get('Status'),
                       'publishedPorts': inspected['HostConfig'].get('PortBindings') or {}})
    record('runtimeIdentity', {'result': 'PASS', 'project': values['BUILDPRO_PROJECT'], 'database': values['BUILDPRO_DATABASE'],
                               'postgresVersionNumber': int(sql('SHOW server_version_num')), 'services': images})
    return values


def prepare():
    run = run_identity(); os.umask(0o077)
    stack.prepare(8443)
    values = stack.settings()
    identity = json.loads((stack.PRIVATE/'demo-identity.json').read_text())
    accounts = {key: {'email': 'catalog-'+key.lower()+'@buildpro.test', 'password': identity['password']}
                for key in ('manager', 'siteEngineer', 'procurementOfficer', 'supplier', 'systemAdministrator', 'multiRole')}
    accounts['android'] = identity.copy()
    fixture = identity | {'accounts': accounts, 'dockerDatabase': values['BUILDPRO_DATABASE'],
                          'dockerProject': values['BUILDPRO_PROJECT'], 'integrationRun': run,
                          'unknownMetadata': {'preserve': ['Catalog', 'Project', {'native': True}]}}
    stack.private_file('integration-fixture.json', json.dumps(fixture))
    test_database = values['BUILDPRO_DATABASE']+'_tests'
    test_user = 'buildpro_verify_'+values['BUILDPRO_PROJECT'].removeprefix('buildpro-docker-')
    test_password = secrets.token_urlsafe(40)
    stack.private_file('backend-test-identity.json', json.dumps({'user': test_user, 'password': test_password, 'database': test_database}))
    stack.private_file('backend-test.connection', f'Host=postgres;Port=5432;Database={test_database};Username={test_user};Password={test_password};Include Error Detail=false')
    # Upgrade regression creates its own additional database. Only this separate,
    # disposable test login receives CREATEDB; owner/API roles are never elevated.
    role_file = stack.PRIVATE/'database-initial-roles.sql'
    role_file.write_text(role_file.read_text()+f'CREATE ROLE "{test_user}" LOGIN PASSWORD \'{test_password}\' NOSUPERUSER CREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;\n')
    override = {'services': {
        'tools': {'environment': {'GITHUB_ACTIONS': 'true', 'BUILDPRO_INTEGRATION_RUN': run},
                  'volumes': ['./.buildpro/docker/integration-fixture.json:/integration/fixture.json']},
        'backend-tests': {'profiles': ['verification'], 'build': {'context': '.', 'dockerfile': 'backend/Dockerfile', 'target': 'integration-tests'},
                          'networks': ['database'], 'secrets': ['test_connection']}},
        'secrets': {'test_connection': {'file': './.buildpro/docker/backend-test.connection'}}}
    stack.private_file('integration-compose.json', json.dumps(override))
    record('prepare', {'result': 'PASS', 'sourceCommit': stack.run(['git', 'rev-parse', 'HEAD'], capture=True).strip()})


def seed():
    values = database_proof(); path = stack.PRIVATE/'integration-fixture.json'
    original = private(path); contract(original, values, run_identity())
    def invoke():
        # The root-owned Docker daemon bind-mounts this one UID-1654, 0600 file.
        # Restore host ownership in all cases; the surrounding directory stays 0700.
        stack.run(['sudo', 'chown', '1654', path], quiet=True)
        try:
            return compose('run', '--rm', '--no-deps', 'tools', 'seed-integration', capture=True)
        finally:
            stack.run(['sudo', 'chown', str(os.getuid()), path], quiet=True)
    invoke()
    fixture = private(path)
    if not all(fixture.get(k) == v for k, v in original.items()):
        raise ValueError('Nested Catalog/unknown fixture envelope changed.')
    counts = sql('SELECT (SELECT count(*) FROM users),(SELECT count(*) FROM organizations),(SELECT count(*) FROM roles),(SELECT count(*) FROM projects),(SELECT count(*) FROM project_members),(SELECT count(*) FROM materials),(SELECT count(*) FROM material_categories)')
    if counts != '12|3|5|0|0|30|2':
        raise ValueError('Unexpected integrated fixture row counts.')
    before = path.read_bytes()
    try:
        invoke()
    except subprocess.CalledProcessError:
        pass
    else:
        raise ValueError('Reused integration fixture was accepted.')
    if path.read_bytes() != before or sql('SELECT (SELECT count(*) FROM users),(SELECT count(*) FROM organizations),(SELECT count(*) FROM roles),(SELECT count(*) FROM projects),(SELECT count(*) FROM project_members),(SELECT count(*) FROM materials),(SELECT count(*) FROM material_categories)') != counts:
        raise ValueError('Rejected fixture reuse changed file or rows.')
    record('fixture', {'result': 'PASS', 'catalogAccounts': 7, 'projectIdentities': 5, 'nestedUnknownPreserved': True, 'reuseRejectedUnchanged': True})


def browser_env():
    return os.environ | {'BUILDPRO_LIVE_KIND': 'docker-step23', 'BUILDPRO_LIVE_WEB_ORIGIN': 'https://localhost:8443',
                         'BUILDPRO_LIVE_FIXTURE_FILE': str(stack.PRIVATE/'integration-fixture.json'),
                         'BUILDPRO_DOCKER_BROWSER_HOME': str(stack.PRIVATE/'browser-home'),
                         'BUILDPRO_DOCKER_BROWSER_PROFILE': str(stack.PRIVATE/'project-browser-profile')}


def browser(command, timeout):
    result = subprocess.run(command, cwd=REPO, env=browser_env(), capture_output=True, text=True, timeout=timeout)
    password = private(stack.PRIVATE/'integration-fixture.json')['password']
    # Browser exception/call-log text may include filled credentials. Emit only
    # the scripts' bounded fixed phase/result messages, sanitized before output.
    for line in (result.stdout+'\n'+result.stderr).splitlines():
        if len(line) <= 512 and (line.startswith('PASS:') or re.fullmatch(r'HTTP: Docker cross-client login status=[0-9]{3}; retry-after-seconds=(?:[0-9]{1,3}|absent)', line)
                or line.startswith(('FAIL: Docker browser verification', 'FAIL: real Project Web check', 'FAIL: Docker cross-client verification'))):
            print(redact(line, password), flush=True)
    if result.returncode:
        raise ValueError('Actual Docker browser gate failed; private call logs suppressed.')


def secret_scan():
    passwords = [json.loads((stack.PRIVATE/'demo-identity.json').read_text())['password'],
                 private(stack.PRIVATE/'backend-test-identity.json')['password'],
                 (stack.PRIVATE/'database-password').read_text().strip()]
    settings = json.loads((stack.PRIVATE/'operator-configuration.json').read_text())
    for key in (settings['ConnectionStrings']['BuildPro'], settings['RuntimeConnection']):
        passwords.append(key.split('Password=', 1)[1].split(';', 1)[0])
    secrets_to_match = passwords + [base64.b64encode(value.encode()).decode() for value in passwords]
    secrets_to_match += [(stack.PRIVATE/name).read_text().strip() for name in ('ca.key', 'server.key')]
    for service in ('postgres', 'api', 'web'):
        output = stack.compose('logs', '--no-color', service, capture=True)
        if any(value and value in output for value in secrets_to_match) or re.search(r'(?i)authorization:\s*bearer|set-cookie:\s*__Host-buildpro-session|BEGIN (?:RSA |ENCRYPTED )?PRIVATE KEY', output):
            raise ValueError('Credential marker detected in private service logs; no raw log is emitted.')
    if stack.PRIVATE.stat().st_mode & 0o077:
        raise ValueError('Private Docker configuration directory is accessible.')
    for name in ('integration-fixture.json', 'backend-test-identity.json', 'backend-test.connection'):
        if (stack.PRIVATE/name).stat().st_mode & 0o077:
            raise ValueError('Integration credential configuration is not owner-only.')
    record('secretBoundaries', {'result': 'PASS', 'knownCredentialMarkersInServiceLogs': 0, 'privateIntegrationFiles0600': True,
                                'privateParent0700': True, 'rawLogsUploaded': False})


def backend_diagnostics(output, code):
    # Whitelisted source method identifiers and numeric counts only. Never copy
    # provider exceptions, SQL, assertion values or connection strings.
    counts = re.findall(r'(?:Passed|Failed)!\s*-\s*Failed:\s*(\d+),\s*Passed:\s*(\d+),\s*Skipped:\s*(\d+)', output)
    methods = re.findall(r'(BuildPro\.[A-Za-z0-9_.]+)(?:\([^\n]*\))? \[FAIL\]', output)
    return {'result': 'FAIL', 'exit': code, 'testCountsFailedPassedSkipped': counts,
            'failedMethods': sorted(set(methods)), 'releaseContextSelectionError': bool(re.search(r"No DbContext named ['\"]Release['\"]", output)),
            'debugArtifactMissing': 'bin/Debug/' in output and bool(re.search(r'does not exist|not found', output, re.I)),
            'modelParityConfirmed': 'No changes' in output}


def start():
    run_identity(); stack.check_local_engine()
    checkpoint('combined-image-build')
    compose('--profile', 'operations', '--profile', 'verification', 'config', '--quiet')
    compose('--profile', 'operations', '--profile', 'verification', 'build', timeout=1200)
    stack.compose('up', '-d', '--wait', '--wait-timeout', '120', 'postgres')
    values = database_proof()
    test_identity = private(stack.PRIVATE/'backend-test-identity.json')
    test_database = values['BUILDPRO_DATABASE']+'_tests'; owner = test_identity['user']
    if not re.fullmatch(r'buildpro_verify_[a-f0-9]{12}', owner) or test_identity['database'] != test_database:
        raise ValueError('Unsafe isolated test identity.')
    # Independent fresh DB for tests that truncate; runtime fixture is never reset.
    sql('CREATE DATABASE "'+test_database+'" OWNER "'+owner+'"', 'postgres')
    if sql("SELECT pg_get_userbyid(datdba)='"+owner+"' FROM pg_database WHERE datname=current_database()", test_database) != 't':
        raise ValueError('Backend test database owner mismatch.')
    if sql("SELECT rolcreatedb AND NOT (rolsuper OR rolcreaterole OR rolreplication OR rolbypassrls) FROM pg_roles WHERE rolname='"+owner+"'", 'postgres') != 't':
        raise ValueError('Isolated test-role capabilities do not match the upgrade regression requirement.')
    checkpoint('combined-backend-tests-and-parity')
    try:
        output = compose('run', '--rm', '--no-deps', 'backend-tests', capture=True, timeout=900)
    except subprocess.CalledProcessError as error:
        record('backend', backend_diagnostics(error.output or '', error.returncode))
        raise
    summaries = re.findall(r'Passed!\s*-\s*Failed:\s*(\d+),\s*Passed:\s*(\d+),\s*Skipped:\s*(\d+)', output)
    if sorted(summaries) != sorted([('0', '147', '0'), ('0', '182', '0')]) or 'No changes' not in output:
        record('backend', backend_diagnostics(output, 0))
        raise ValueError('Combined backend counts/skips/model parity did not match required gates.')
    sql('ALTER ROLE "'+owner+'" NOLOGIN NOCREATEDB', 'postgres')
    if sql("SELECT NOT rolcanlogin AND NOT rolcreatedb FROM pg_roles WHERE rolname='"+owner+"'", 'postgres') != 't':
        raise ValueError('Test-role capability revocation failed.')
    record('backend', {'result': 'PASS', 'unit': 147, 'integration': 182, 'failed': 0, 'skipped': 0, 'modelParity': 'PASS',
                       'separateOwnedDockerDatabase': True, 'testRoleLoginCreateDatabaseRevoked': True})
    checkpoint('runtime-migrations-and-fixture')
    stack.operation('migrate'); stack.operation('migrate'); seed()
    checkpoint('runtime-health-and-security')
    stack.compose('up', '-d', '--wait', '--wait-timeout', '180')
    runtime_proof(); docker_ci.negatives(); stack.mobile_smoke()
    checkpoint('existing-docker-browser-and-restart-smoke')
    browser(['node', 'web/e2e/docker-stack.mjs'], 420)
    docker_ci.inspect_images()
    record('docker', {'result': 'PASS', 'migrations': 5, 'idempotency': 'PASS', 'runtimeRole': 'restricted', 'tlsBothHops': True, 'noApiDatabaseHostPorts': True, 'baselineCookieKeysRestartSmoke': 'PASS'})
    checkpoint('five-catalog-live-scenarios')
    # Run from web without exposing browser exception/call logs to the console.
    result = subprocess.run(['npx', 'playwright', 'test', '--config=playwright.docker.config.js'], cwd=REPO/'web', env=browser_env(), stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, timeout=420)
    for line in result.stdout.splitlines():
        if re.fullmatch(r'(PASS|FAIL): Docker Catalog live scenario [0-9]+|Docker Catalog live conclusion: [a-z]+|DETAIL: Docker Catalog failure scenario=[0-9]+; assertion-lines=(?:[0-9,]+|unavailable)', line):
            print(line, flush=True)
    if result.returncode or result.stdout.count('PASS: Docker Catalog live scenario ') != 5:
        raise ValueError('Five actual Docker Catalog live scenarios did not pass.')
    record('catalogLive', {'result': 'PASS', 'scenarios': 5, 'mocks': False})
    checkpoint('nine-project-live-operations')
    browser(['node', 'web/e2e/docker-projects.mjs'], 420)
    record('projectLive', {'result': 'PASS', 'operations': 9, 'mocks': False})
    checkpoint('respect-default-quota-before-shared-project-create')
    authentication_quiescence()
    checkpoint('react-shared-project-create-and-navigation')
    browser(['node', 'web/e2e/docker-cross-client.mjs', 'create'], 180)
    record('reactCreate', {'result': 'PASS', 'sharedRecordReady': True})
    secret_scan()


def native():
    run = run_identity(); values = runtime_proof(); fixture = private(stack.PRIVATE/'integration-fixture.json')
    contract(fixture, values, run)
    shared = private(stack.PRIVATE/'cross-client.json')
    if shared['managerId'] != fixture['managerId'] or shared['buyerId'] != fixture['buyerId']:
        raise ValueError('Cross-client identity does not match seeded Docker identity.')
    root = stack.PRIVATE/'native'; root.mkdir(mode=0o700, exist_ok=False)
    defines = {'BUILDPRO_E2E_API': 'https://10.0.2.2:8443', 'BUILDPRO_E2E_KIND': 'docker-step23',
               'BUILDPRO_E2E_DISPOSABLE': values['BUILDPRO_DATABASE'], 'BUILDPRO_E2E_DOCKER_PROJECT': values['BUILDPRO_PROJECT'],
               'BUILDPRO_E2E_RUN': run, 'BUILDPRO_E2E_EMAIL': fixture['email'], 'BUILDPRO_E2E_PASSWORD': fixture['password'],
               'BUILDPRO_E2E_CA_BASE64': base64.b64encode((stack.PRIVATE/'ca.crt').read_bytes()).decode(),
               'BUILDPRO_E2E_MANAGER_ID': fixture['managerId'], 'BUILDPRO_E2E_BUYER_ID': fixture['buyerId'],
               'BUILDPRO_E2E_CROSS_PROJECT_ID': shared['id'], 'BUILDPRO_E2E_CROSS_BEFORE': shared['before'],
               'BUILDPRO_E2E_CROSS_AFTER': shared['after']}
    for role in ('engineer', 'procurement', 'supplier', 'administrator', 'foreign'):
        defines['BUILDPRO_E2E_'+role.upper()+'_EMAIL'] = fixture[role+'Email']
    path = root/'defines.json'; path.write_text(json.dumps(defines)); path.chmod(0o600); private(path)
    env = build_environment(path)
    version = json.loads((Path(env['FLUTTER_ROOT'])/'bin/cache/flutter.version.json').read_text())
    if version['frameworkVersion'] != '3.47.7' or not version['dartSdkVersion'].startswith('3.13.5'):
        raise ValueError('Pinned Flutter/Dart tooling is required.')
    checkpoint('private-diagnostic-sdk-copy')
    env, sdk_digest = dds_observer.install(env, root)
    record('ddsObservation', {'result': 'DIAGNOSTIC_ONLY', 'sdkVersionUnchanged': True, 'originalDartSha256': sdk_digest,
                              'protocolForwardedUnchanged': True, 'extraOwnedParentMayAffectTiming': True,
                              'originalSdkModified': False, 'rawProtocolArgvEnvironmentRecorded': False})
    received = 0
    def on_signal(number, _frame):
        nonlocal received
        received = number
    for number in (signal.SIGINT, signal.SIGTERM): signal.signal(number, on_signal)
    commands = [('storage', 'secure_storage_test.dart', 720, 'E2E secure storage:', 1),
                ('authentication', 'authentication_e2e_test.dart', 480, 'E2E authentication:', 5),
                ('projects', 'projects_e2e_test.dart', 720, 'E2E Projects:', 1)]
    for label, target, timeout, marker, required in commands:
        checkpoint('native-'+label)
        events = root/('dds-'+label+'.jsonl'); events.touch(mode=0o600, exist_ok=False)
        env['BUILDPRO_DDS_EVENTS'] = str(events)
        if not native_diagnostics(env, fixture['password']): raise ValueError('Native API35 device preflight failed.')
        counts = {'bodyPhases': 0, 'ddsFailures': 0, 'sharedUpdate': False}
        def emit(line):
            if marker in line: counts['bodyPhases'] += 1
            if 'Failed to start DDS' in line: counts['ddsFailures'] += 1
            if 'PASS: native read React-created Project and persisted authorized update through Docker.' in line: counts['sharedUpdate'] = True
            print(line, flush=True)
        command = ['flutter', 'test', 'integration_test/'+target, '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose']
        if label != 'storage': command.append('--dart-define-from-file='+str(path))
        monitor = None; guest = None
        if label == 'authentication':
            try:
                monitor = transport_observer.Monitor(env, events, REPO)
                monitor.start()
                try:
                    guest = guest_observer.Monitor(monitor, events)
                    guest.start()
                except Exception:
                    guest = None
                    record('guest_authentication', {'result': 'UNKNOWN'})
            except Exception:
                monitor = None
                record('transport_authentication', {'result': 'UNAVAILABLE'})
        code = None
        try:
            code = run_command(command, cwd=REPO/'mobile', env=env, password=fixture['password'], label='Docker native '+label,
                               timeout=timeout, interrupted=lambda: received, emit=emit)
        finally:
            if guest:
                try: guest_result = guest.stop(failed=code != 0)
                except Exception: guest_result = {'result': 'UNKNOWN'}
                record('guest_authentication', guest_result)
                print('GUEST_OBSERVATION: '+guest_result['result']+'; typed bounded details in safe artifact.', flush=True)
            if monitor:
                try: transport = monitor.stop(failed=code != 0 and guest is None)
                except Exception: transport = {'result': 'UNAVAILABLE'}
                record('transport_authentication', transport)
                print('TRANSPORT_OBSERVATION: '+transport['result']+'; typed bounded details in safe artifact.', flush=True)
        native_diagnostics(env, fixture['password'])
        observations = dds_observer.summary(events)
        ports = [x['port'] for x in observations if x['event'] == 'vm_tcp']
        dds_observer.transport(events, ports[-1] if ports else 0, 'after_command')
        dds_observer.observe_lifetime(events)
        observations = dds_observer.summary(events)
        record('dds_'+label, {'result': 'OBSERVED' if any(x['event'] == 'spawn' for x in observations) else 'NOT_OBSERVED', 'events': observations,
                              'exitObservationMissing': not any(x['event'] == 'exit' for x in observations)})
        print('DDS_OBSERVATION: '+json.dumps(observations, separators=(',', ':')), flush=True)
        passed = code == 0 and counts['bodyPhases'] >= required and (label != 'projects' or counts['sharedUpdate'])
        record('native_'+label, {'result': 'PASS' if passed else 'FAIL', 'exit': code, **counts})
        if not passed: raise ValueError('Native '+label+' gate failed; no automatic retry.')


def finish():
    run_identity(); runtime_proof()
    checkpoint('feature-persistence-and-react-refresh')
    stack.persistence()  # Feature records already exist; verify them after both restarts.
    browser(['node', 'web/e2e/docker-cross-client.mjs', 'verify'], 180)
    fixture = private(stack.PRIVATE/'integration-fixture.json'); shared = private(stack.PRIVATE/'cross-client.json')
    if not re.fullmatch(r'[0-9a-f-]{36}', shared['id']) or not re.fullmatch(r'[A-Za-z0-9 -]{1,200}', shared['after']):
        raise ValueError('Invalid synthetic cross-client proof.')
    if sql("SELECT name='"+shared['after']+"' AND organization_id='"+fixture['buyerId']+"'::uuid FROM projects WHERE project_id='"+shared['id']+"'::uuid") != 't':
        raise ValueError('Same Docker database did not contain the Flutter update.')
    docker_ci.inspect_images()
    secret_scan()
    confirmed = private(stack.PRIVATE/'cross-confirmation.json')
    record('crossClient', {'result': 'PASS', 'reactCreateNativeReadUpdateReactRefresh': True, 'sameDatabaseRow': True,
                           'syntheticRecordId': shared['id'], 'syntheticOrganizationId': fixture['buyerId'],
                           'revisionChanged': confirmed['reactRevision'] != confirmed['observedRevision'],
                           'featureDataSurvivesApiDatabaseRestart': True})


def cleanup():
    run_identity()
    if (stack.PRIVATE/'owner.json').exists():
        stack.check_local_engine(); stack.destroy(stack.settings()['BUILDPRO_PROJECT'])
        record('cleanup', {'result': 'PASS', 'onlyOwnedVolumesRemoved': True})
    else:
        record('cleanup', {'result': 'PASS', 'nothingCreated': True})


if __name__ == '__main__':
    os.umask(0o077)
    stage = sys.argv[1] if len(sys.argv) == 2 else ''
    try:
        actions = {'prepare': prepare, 'start': start, 'native': native, 'finish': finish, 'cleanup': cleanup, 'diagnostics': stack.sanitized_logs}
        if stage not in actions: raise ValueError('Select an explicit verification stage.')
        actions[stage]()
        print('PASS: Step 2.3 '+stage+' completed.', flush=True)
    except Exception as error:
        # No exception text/stack/provider output is written, even on failure.
        record(stage or 'invocation', {'result': 'FAIL', 'phase': PHASE, 'category': type(error).__name__,
                                      'exit': error.returncode if isinstance(error, subprocess.CalledProcessError) else None,
                                      'diagnostics': 'fixed categories only; credentials/private payloads suppressed'})
        print('FAIL: Step 2.3 '+stage+'; dependent gates blocked, private diagnostics suppressed.', file=sys.stderr)
        sys.exit(1)
