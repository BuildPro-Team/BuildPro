"""Portable, explicit operations for BuildPro's owned disposable Docker demo.
Never prints credentials, raw container inspection, request bodies or private logs.
"""
import argparse
import getpass
import ipaddress
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import ssl
import stat
import subprocess
import sys
import urllib.error
import urllib.request

REPO = Path(__file__).resolve().parents[2]
PRIVATE = REPO / '.buildpro' / 'docker'
SELINUX_ENFORCE = Path('/sys/fs/selinux/enforce')
MOUNTED_FILES = (
    'api-configuration.json', 'ca.crt', 'database-initial-roles.sql', 'database-password',
    'demo-identity.json', 'operator-configuration.json', 'server.crt', 'server.key',
)


def run(args, *, capture=False, quiet=False, env=None, timeout=600):
    result = subprocess.run([str(x) for x in args], cwd=REPO, env=env,
                            stdout=subprocess.PIPE if capture else (subprocess.DEVNULL if quiet else None),
                            stderr=subprocess.DEVNULL, timeout=timeout, check=True, text=True)
    return result.stdout if capture else ''


def private_file(name, content, mounted=False):
    path = PRIVATE / name
    path.write_text(content, encoding='utf-8')
    # Compose file secrets are bind mounts; uid/mode remapping isn't portable.
    # A 0700 parent/Windows ACL protects host files; 0644 permits container UID 1654.
    path.chmod(0o644 if mounted else 0o600)
    return path


def label_selinux_mounts():
    if not SELINUX_ENFORCE.is_file() or SELINUX_ENFORCE.read_text().strip() != '1':
        return
    folder = PRIVATE.lstat()
    if PRIVATE.resolve() != PRIVATE or folder.st_uid != os.getuid() or stat.S_IMODE(folder.st_mode) != 0o700:
        raise ValueError('SELinux labeling requires an owned, private Docker configuration directory.')
    paths = [PRIVATE / name for name in MOUNTED_FILES]
    for path in paths:
        item = path.lstat()
        if not stat.S_ISREG(item.st_mode) or item.st_nlink != 1 or item.st_uid != folder.st_uid:
            raise ValueError('SELinux labeling requires owned regular Docker mount files.')
    # Compose mounts file secrets read-only and cannot request SELinux relabeling for them.
    # The shared container file label lets the intended services read the mounted files.
    try:
        run(['chcon', '-h', '-t', 'container_file_t', '--', *paths], quiet=True)
    except (OSError, subprocess.CalledProcessError):
        raise ValueError('SELinux could not label the owned Docker mount files.') from None


def prepare(port, lan_address=None):
    if not 1024 <= port <= 65535:
        raise ValueError('Choose an unprivileged HTTPS port between 1024 and 65535.')
    hosts = ['localhost', '127.0.0.1', '10.0.2.2']
    if lan_address:
        address = ipaddress.ip_address(lan_address)
        if address.version != 4 or not address.is_private or address.is_loopback or address.is_unspecified:
            raise ValueError('LAN opt-in requires one specific private IPv4 interface address.')
        hosts.append(str(address))
    if PRIVATE.exists():
        raise ValueError('Private configuration already exists; refusing to rotate credentials or replace data identity.')
    if not shutil.which('openssl'):
        raise ValueError('Install OpenSSL before preparing local TLS.')
    PRIVATE.mkdir(parents=True, mode=0o700)
    PRIVATE.chmod(0o700)
    if os.name == 'nt':
        run(['icacls', PRIVATE, '/inheritance:r', '/grant:r', f'{getpass.getuser()}:(OI)(CI)F'], quiet=True)
    identity = secrets.token_hex(6)
    project = 'buildpro-docker-' + identity
    database = 'buildpro_test_docker_' + identity
    username = 'buildpro_' + identity
    bootstrap_username = 'buildpro_bootstrap_' + identity
    runtime_username = 'buildpro_app_' + identity
    password = secrets.token_urlsafe(40)
    bootstrap_password = secrets.token_urlsafe(40)
    runtime_password = secrets.token_urlsafe(40)
    values = {
        'BUILDPRO_PROJECT': project,
        'BUILDPRO_DATABASE': database,
        'BUILDPRO_DATABASE_USER': username,
        'BUILDPRO_BOOTSTRAP_USER': bootstrap_username,
        'BUILDPRO_HOSTS': ' '.join(hosts),
        'BUILDPRO_BIND_ADDRESS': lan_address or '127.0.0.1',
        'BUILDPRO_HTTPS_PORT': str(port),
    }
    private_file('.env', ''.join(f'{key}={value}\n' for key, value in values.items()))
    private_file('owner.json', json.dumps({'project': project, 'database': database, 'owner': username}))
    private_file('database-password', bootstrap_password, mounted=True)
    connection = f'Host=postgres;Port=5432;Database={database};Username={username};Password={password};Include Error Detail=false'
    runtime_connection = f'Host=postgres;Port=5432;Database={database};Username={runtime_username};Password={runtime_password};Include Error Detail=false'
    # PostgreSQL 18 forbids demoting its bootstrap superuser. Keep that identity
    # server-only; create separate non-superuser owner and DML application logins.
    private_file('database-initial-roles.sql',
                 f'CREATE ROLE "{username}" LOGIN PASSWORD \'{password}\' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;\n'
                 f'CREATE ROLE "{runtime_username}" LOGIN PASSWORD \'{runtime_password}\' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;\n'
                 f'GRANT pg_read_all_settings TO "{username}";\n'
                 'REVOKE CONNECT, TEMPORARY ON DATABASE postgres, template1 FROM PUBLIC;\n'
                 f'ALTER DATABASE "{database}" OWNER TO "{username}";\n', mounted=True)
    private_file('operator-configuration.json', json.dumps({
        'ConnectionStrings': {'BuildPro': connection},
        'RuntimeConnection': runtime_connection,
        'RuntimeUser': runtime_username,
    }), mounted=True)
    private_file('api-configuration.json', json.dumps({
        'ConnectionStrings': {'BuildPro': runtime_connection}, 'AllowedHosts': ';'.join(hosts + ['api']),
        'Logging': {'LogLevel': {'Default': 'Warning', 'Microsoft': 'Warning', 'Microsoft.EntityFrameworkCore': 'None'}},
    }), mounted=True)
    smoke_identity = {'email': 'docker-demo@buildpro.test', 'password': secrets.token_urlsafe(32)}
    graduation_accounts = {
        key: {'email': f'{local}@buildpro.test', 'password': secrets.token_urlsafe(32)}
        for key, local in {
            'manager': 'graduation-manager',
            'siteEngineer': 'graduation-engineer',
            'supplier': 'graduation-supplier',
            'uninvitedSupplier': 'graduation-other-supplier',
            'systemAdministrator': 'graduation-platform',
        }.items()
    }
    graduation_accounts['procurementOfficer'] = smoke_identity
    private_file('demo-identity.json', json.dumps({
        **smoke_identity, 'graduationAccounts': graduation_accounts,
    }), mounted=True)
    run(['openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-days', '30', '-subj', '/CN=BuildPro private local demo CA',
         '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign',
         '-keyout', PRIVATE / 'ca.key', '-out', PRIVATE / 'ca.crt'], quiet=True)
    run(['openssl', 'req', '-newkey', 'rsa:2048', '-nodes', '-subj', '/CN=localhost',
         '-keyout', PRIVATE / 'server.key', '-out', PRIVATE / 'server.csr'], quiet=True)
    sans = ['DNS:api', 'DNS:localhost'] + ['IP:' + host for host in hosts if host != 'localhost']
    private_file('server.ext', 'basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=' + ','.join(sans) + '\n')
    run(['openssl', 'x509', '-req', '-in', PRIVATE / 'server.csr', '-CA', PRIVATE / 'ca.crt', '-CAkey', PRIVATE / 'ca.key',
         '-CAcreateserial', '-days', '14', '-extfile', PRIVATE / 'server.ext', '-out', PRIVATE / 'server.crt'], quiet=True)
    for path in PRIVATE.iterdir():
        path.chmod(0o644 if path.name in MOUNTED_FILES else 0o600)
    label_selinux_mounts()
    print('PASS: unique disposable stack configuration prepared; protect .buildpro/docker and trust only its ca.crt. No trust store was changed.')


def settings():
    values = dict(line.split('=', 1) for line in (PRIVATE / '.env').read_text().splitlines() if line and not line.startswith('#'))
    owner = json.loads((PRIVATE / 'owner.json').read_text())
    if not re.fullmatch(r'buildpro-docker-[a-f0-9]{12}', values['BUILDPRO_PROJECT']):
        raise ValueError('Invalid owned project.')
    if (owner['project'], owner['database'], owner['owner']) != (values['BUILDPRO_PROJECT'], values['BUILDPRO_DATABASE'], values['BUILDPRO_DATABASE_USER']):
        raise ValueError('Configuration differs from ownership record.')
    return values


def docker_env():
    # Ignore inherited application/Compose overrides, especially connection/test values.
    env = {key: value for key, value in os.environ.items() if not key.startswith(('BUILDPRO_', 'COMPOSE_'))}
    return env


def compose(*args, capture=False, quiet=False, timeout=600):
    values = settings()
    return run(['docker', 'compose', '--env-file', PRIVATE / '.env', '-f', REPO / 'compose.yaml',
                '--project-name', values['BUILDPRO_PROJECT'], *args], capture=capture, quiet=quiet, env=docker_env(), timeout=timeout)


def check_local_engine():
    if not shutil.which('docker'):
        raise ValueError('Docker Engine/Desktop with Compose v2 is required; Docker was not found.')
    env = docker_env()
    # DOCKER_CONTEXT takes precedence over DOCKER_HOST in the Docker CLI.
    endpoint = None if env.get('DOCKER_CONTEXT') else env.get('DOCKER_HOST')
    if not endpoint:
        context = json.loads(run(['docker', 'context', 'inspect'], capture=True, env=env))[0]
        endpoint = context['Endpoints']['docker']['Host']
    if not endpoint.startswith(('unix://', 'npipe://')):
        raise ValueError('Refusing non-local Docker context; use a local Engine or Docker Desktop.')
    run(['docker', 'info', '--format', '{{.ServerVersion}}'], capture=True, env=env)


def assert_volume(info, project, key):
    labels = info.get('Labels') or {}
    if (labels.get('io.buildpro.owner') != project or labels.get('io.buildpro.disposable') != 'true'
            or labels.get('com.docker.compose.project') != project
            or labels.get('com.docker.compose.volume') != key):
        raise ValueError('Volume ownership/isolation proof failed; no mutation permitted.')


def ownership():
    """Independent Docker proof before the tool's PostgreSQL proof. Prefix alone is insufficient."""
    values = settings()
    project = values['BUILDPRO_PROJECT']
    container = compose('ps', '-q', 'postgres', capture=True).strip()
    if not re.fullmatch(r'[a-f0-9]{12,64}', container):
        raise ValueError('Owned PostgreSQL container is not running; run db-up first.')
    info = json.loads(run(['docker', 'inspect', container], capture=True, env=docker_env()))[0]
    labels = info['Config'].get('Labels') or {}
    if labels.get('com.docker.compose.project') != project or labels.get('com.docker.compose.service') != 'postgres':
        raise ValueError('Container project ownership failed.')
    if info['Config']['Image'] != 'postgres:18' or not info['State']['Running']:
        raise ValueError('Expected running PostgreSQL 18 service.')
    bootstrap = 'buildpro_bootstrap_' + project.removeprefix('buildpro-docker-')
    if values['BUILDPRO_BOOTSTRAP_USER'] != bootstrap:
        raise ValueError('Unexpected bootstrap identity.')
    expected = ['POSTGRES_DB=' + values['BUILDPRO_DATABASE'], 'POSTGRES_USER=' + bootstrap, 'PGDATA=/var/lib/postgresql/18/docker']
    if not all(item in info['Config']['Env'] for item in expected) or any(info['NetworkSettings']['Ports'].values()):
        raise ValueError('PostgreSQL identity or private network proof failed.')
    mounts = [mount for mount in info['Mounts'] if mount['Destination'] == '/var/lib/postgresql']
    if len(mounts) != 1 or mounts[0]['Type'] != 'volume':
        raise ValueError('Expected dedicated named PostgreSQL volume.')
    volume = json.loads(run(['docker', 'volume', 'inspect', mounts[0]['Name']], capture=True, env=docker_env()))[0]
    assert_volume(volume, project, 'postgres_data')
    networks = list(info['NetworkSettings']['Networks'])
    if len(networks) != 1:
        raise ValueError('Database has unexpected network access.')
    network = json.loads(run(['docker', 'network', 'inspect', networks[0]], capture=True, env=docker_env()))[0]
    if not network['Internal'] or network['Labels'].get('com.docker.compose.project') != project:
        raise ValueError('Database must use its owned internal network.')
    return info


def operation(command):
    ownership()
    try:
        compose('run', '--rm', '--no-deps', 'tools', command, capture=True)
    except subprocess.CalledProcessError as error:
        phase = re.search(r'FAIL: container operation phase=([a-z-]+)', error.output or '')
        state = re.search(r'; sqlstate=([A-Z0-9]{5});', error.output or '')
        raise ValueError('Guarded ' + command + ' failed at ' + (phase[1] if phase else 'operator-start') + (' (SQLSTATE ' + state[1] + ')' if state else '') + '; dependent checks are blocked.') from None
    print('PASS: guarded ' + command + ' completed (target, ownership, version and model parity verified).')


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def client():
    context = ssl.create_default_context(cafile=str(PRIVATE / 'ca.crt'))
    return urllib.request.build_opener(urllib.request.HTTPSHandler(context=context), NoRedirect())


def origin():
    values = settings()
    host = values['BUILDPRO_BIND_ADDRESS'] if values['BUILDPRO_BIND_ADDRESS'] != '127.0.0.1' else 'localhost'
    return f"https://{host}:{values['BUILDPRO_HTTPS_PORT']}"


def request(opener, path, *, body=None, headers=None, method=None):
    data = None if body is None else json.dumps(body).encode()
    request_headers = {'Accept': 'application/json', **(headers or {})}
    if body is not None:
        request_headers['Content-Type'] = 'application/json'
    req = urllib.request.Request(origin() + path, data=data, headers=request_headers, method=method)
    try:
        with opener.open(req, timeout=15) as response:
            return response.status, response.headers, response.read()
    except urllib.error.HTTPError as error:
        return error.code, error.headers, error.read()


def health():
    operation('status')  # SELECT + migrations/parity, separate from general HTTP health.
    status, _, body = request(client(), '/api/v1/health')
    if status != 200 or json.loads(body)['status'] != 'healthy':
        raise ValueError('Verified HTTPS API health failed.')
    print('PASS: HTTPS API liveness AND PostgreSQL ownership/connectivity/current schema verified.')


def mobile_smoke_identity(fixture):
    accounts = fixture.get('graduationAccounts')
    if isinstance(accounts, dict):
        for key in ('uninvitedSupplier', 'procurementOfficer'):
            if isinstance(accounts.get(key), dict):
                return accounts[key]
    return fixture


def mobile_smoke():
    fixture = json.loads((PRIVATE / 'demo-identity.json').read_text())
    identity = mobile_smoke_identity(fixture)
    opener = client()
    status, headers, body = request(opener, '/api/v1/auth/mobile/login',
                                    body={field: identity[field] for field in ('email', 'password')})
    if status != 200 or 'no-store' not in headers.get('Cache-Control', '') or headers.get('Set-Cookie'):
        raise ValueError('Native HTTPS login transport failed.')
    token = json.loads(body)['sessionToken']
    authorization = {'Authorization': 'Bearer ' + token}
    if request(opener, '/api/v1/me', headers=authorization)[0] != 200:
        raise ValueError('Native Bearer read failed.')
    if request(opener, '/api/v1/auth/logout', headers=authorization, method='POST')[0] != 204:
        raise ValueError('Native Bearer logout failed.')
    if request(opener, '/api/v1/me', headers=authorization)[0] != 401:
        raise ValueError('Revoked native token was accepted.')
    print('PASS: real verified-HTTPS native Bearer login/read/logout/replay rejection; Android/secure storage NOT VERIFIED by this transport check.')


def fingerprint_keys():
    # Only a digest leaves the container, never key XML or key values.
    script = 'test -n "$(find /var/lib/buildpro/keys -type f -name \"key-*.xml\" -print -quit)" && find /var/lib/buildpro/keys -type f -exec sha256sum {} + | sort | sha256sum'
    return compose('exec', '-T', 'api', 'sh', '-c', script, capture=True).strip()


def persistence():
    health()
    before = fingerprint_keys()
    if not re.fullmatch(r'[a-f0-9]{64}\s+-', before):
        raise ValueError('Key persistence fingerprint unavailable.')
    compose('up', '-d', '--force-recreate', '--wait', '--wait-timeout', '180', 'api', 'web', quiet=True)
    health()
    if fingerprint_keys() != before:
        raise ValueError('Data Protection keys changed across container recreation.')
    compose('restart', 'postgres', quiet=True)
    compose('up', '-d', '--wait', '--wait-timeout', '180', quiet=True)
    mobile_smoke()  # Existing synthetic user/session store proves data survived DB restart.
    print('PASS: Data Protection keys survived API recreation and synthetic data survived PostgreSQL restart.')


def sanitized_logs():
    for service in ('postgres', 'api', 'web'):
        raw = compose('logs', '--no-color', '--tail', '200', service, capture=True)
        # Emit only fixed categories/counts, never a copied request, query or exception.
        errors = sum(bool(re.search(r'\b(error|fail|fatal|panic)\b', line, re.I)) for line in raw.splitlines())
        print(f'{service}: {len(raw.splitlines())} recent log lines; {errors} possible error markers. Private raw diagnostics are intentionally suppressed.')
    compose('ps')


def destroy(confirmation):
    values = settings()
    project = values['BUILDPRO_PROJECT']
    if confirmation != project:
        raise ValueError('Destruction requires --confirm-project with the exact owned disposable project name.')
    # Check every existing volume before down/removal; never use broad prune/down -v.
    names = run(['docker', 'volume', 'ls', '--filter', 'label=com.docker.compose.project=' + project, '--format', '{{.Name}}'], capture=True, env=docker_env()).splitlines()
    for name in names:
        info = json.loads(run(['docker', 'volume', 'inspect', name], capture=True, env=docker_env()))[0]
        key = (info.get('Labels') or {}).get('com.docker.compose.volume')
        if key not in ('postgres_data', 'protection_keys'):
            raise ValueError('Unexpected volume; refusing destructive cleanup.')
        assert_volume(info, project, key)
    compose('--profile', 'operations', 'down', '--remove-orphans', quiet=True)
    for name in names:
        run(['docker', 'volume', 'rm', name], quiet=True, env=docker_env())
    print('PASS: removed only the explicitly confirmed owned disposable stack volumes. Private configuration retained.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('command', choices=['prepare', 'config', 'build', 'db-up', 'migrate', 'seed-demo', 'seed-graduation', 'up', 'status', 'health', 'mobile-smoke', 'persistence', 'logs', 'restart', 'down', 'destroy-disposable'])
    parser.add_argument('--port', type=int, default=8443)
    parser.add_argument('--lan-address')
    parser.add_argument('--confirm-project')
    args = parser.parse_args()
    if args.command == 'prepare':
        prepare(args.port, args.lan_address)
        return
    settings()
    check_local_engine()
    command = args.command
    if command in ('db-up', 'up', 'restart'):
        label_selinux_mounts()
    if command == 'config': compose('config', '--quiet')
    elif command == 'build': compose('--profile', 'operations', 'build')
    elif command == 'db-up': compose('up', '-d', '--wait', '--wait-timeout', '120', 'postgres')
    elif command in ('migrate', 'seed-demo', 'seed-graduation'): operation(command)
    elif command == 'up':
        operation('status')  # Failed or missing migration blocks startup/verification.
        compose('up', '-d', '--wait', '--wait-timeout', '180')
    elif command == 'status':
        compose('ps')
        operation('status')
    elif command == 'health': health()
    elif command == 'mobile-smoke': mobile_smoke()
    elif command == 'persistence': persistence()
    elif command == 'logs': sanitized_logs()
    elif command == 'restart':
        ownership()
        compose('restart')
        compose('up', '-d', '--wait', '--wait-timeout', '180')
        health()
    elif command == 'down': compose('--profile', 'operations', 'down')
    elif command == 'destroy-disposable': destroy(args.confirm_project)


if __name__ == '__main__':
    try:
        main()
    except ValueError as error:
        # Our validation messages and JSON parse locations contain no secret values.
        print('FAIL: ' + str(error), file=sys.stderr)
        sys.exit(1)
    except (OSError, KeyError, AssertionError, subprocess.SubprocessError, ssl.SSLError):
        print('FAIL: Docker operation did not complete. Check prerequisites, private config, service status and ownership; credentials and raw diagnostics suppressed.', file=sys.stderr)
        sys.exit(1)
