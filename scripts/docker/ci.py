"""Owned disposable Docker CI only. No public deployment, image publication or broad cleanup."""
import json
import os
import re
import subprocess
import sys
import time
import stack


def inspect_images():
    values = stack.settings()
    for service in ('api', 'postgres', 'web'):
        container = stack.compose('ps', '-q', service, capture=True).strip()
        info = json.loads(stack.run(['docker', 'inspect', container], capture=True))[0]
        if info['State'].get('Health', {}).get('Status') != 'healthy':
            raise ValueError('Service is not healthy.')
        published = info['HostConfig'].get('PortBindings') or {}
        if service != 'web' and any(published.values()):
            raise ValueError('Private service exposes a host bypass.')
        if service == 'web' and published != {'8443/tcp': [{'HostIp': '127.0.0.1', 'HostPort': values['BUILDPRO_HTTPS_PORT']}]}:
            raise ValueError('Unexpected public listener.')
        if service == 'api':
            if info['Config']['User'] != '1654' or not info['HostConfig']['ReadonlyRootfs']:
                raise ValueError('API runtime user/filesystem boundary failed.')
            if stack.compose('exec', '-T', 'api', 'dotnet', '--list-sdks', capture=True).strip():
                raise ValueError('SDK shipped in API runtime.')
            mounts = [item for item in info['Mounts'] if item['Destination'] == '/var/lib/buildpro/keys']
            if len(mounts) != 1 or mounts[0]['Type'] != 'volume':
                raise ValueError('Missing persistent keys volume.')
            volume = json.loads(stack.run(['docker', 'volume', 'inspect', mounts[0]['Name']], capture=True))[0]
            stack.assert_volume(volume, values['BUILDPRO_PROJECT'], 'protection_keys')
            stack.compose('exec', '-T', 'api', 'sh', '-c', 'test "$(stat -c %a /var/lib/buildpro/keys)" = 700', quiet=True)
            stack.compose('exec', '-T', 'api', 'sh', '-c', 'test ! -e /run/secrets/operator_configuration && test ! -e /run/secrets/database_password', quiet=True)
        if service in ('api', 'web'):
            image = info['Image']
            # Inspect the IMAGE without runtime secret mounts, plus layer history.
            stack.run(['docker', 'run', '--rm', '--network', 'none', '--entrypoint', 'sh', image, '-c',
                       'test ! -e /run/secrets/tls_key && test ! -e /app/appsettings.Production.json && test ! -d /src && test ! -d /root/.nuget'], quiet=True)
            history = stack.run(['docker', 'history', '--no-trunc', image], capture=True)
            for name in ('database-password', 'demo-identity.json', 'ca.key', 'server.key'):
                secret = (stack.PRIVATE / name).read_text()
                if name == 'demo-identity.json': secret = json.loads(secret)['password']
                if secret in history:
                    raise ValueError('Secret found in image history.')
            runtime_password = json.loads((stack.PRIVATE / 'operator-configuration.json').read_text())['RuntimeConnection'].split('Password=', 1)[1].split(';', 1)[0]
            if runtime_password in history:
                raise ValueError('Runtime credential found in image history.')
    stack.ownership()
    print('PASS: health, loopback entry, no API/DB ports, internal DB network, volume ownership, non-root/read-only API, key permissions, SDK/secret-free runtime images.')


def negatives():
    opener = stack.client()
    # Client forwarding metadata cannot change the actual TLS/Host/Origin boundary.
    status, _, _ = stack.request(opener, '/api/v1/auth/login', body={'email': 'negative@buildpro.test', 'password': 'noncredential'},
                                  headers={'Origin': 'https://attacker.invalid', 'X-Forwarded-Proto': 'https', 'X-Forwarded-Host': 'attacker.invalid'})
    if status != 400:
        raise ValueError('Forged origin was accepted.')
    status, headers, _ = stack.request(opener, '/api/v1/auth/mobile/login', body={'email': 'negative@buildpro.test', 'password': 'noncredential'},
                                       headers={'X-Forwarded-Proto': 'http', 'X-Forwarded-Host': 'attacker.invalid'})
    if status != 401 or headers.get('Location'):
        raise ValueError('Forwarded metadata influenced native TLS/credential redirects.')
    print('PASS: unsafe foreign Origin rejected and forged forwarding metadata cannot downgrade/rewrite verified TLS.')


def showcase_identity_counts(output):
    match = re.search(r'^PASS: guarded showcase identities \(created (\d+), reused (\d+)\)\.$', output, re.M)
    if match is None:
        raise ValueError('Live showcase seeder returned no guarded identity evidence.')
    return int(match.group(1)), int(match.group(2))


def showcase_record_counts(output):
    return [(int(created), int(reused)) for _, created, reused in re.findall(
        r'^  ([a-z0-9_]+): (\d+) / (\d+)$', output, re.M)]


def verify_showcase_initial_seed(output):
    if showcase_identity_counts(output) != (6, 0):
        raise ValueError('Fresh showcase seed did not create exactly six isolated accounts.')
    records = showcase_record_counts(output)
    if not records or sum(created for created, _ in records) == 0:
        raise ValueError('Fresh showcase seed returned no created-record evidence.')


def verify_showcase_replay(output):
    if showcase_identity_counts(output) != (0, 6):
        raise ValueError('Showcase rerun did not reuse all six existing accounts.')
    records = showcase_record_counts(output)
    if not records or any(created != 0 for created, _ in records) or sum(reused for _, reused in records) == 0:
        raise ValueError('Showcase rerun created records or returned no record-reuse evidence.')


def main():
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise ValueError('This runner requires disposable GitHub Actions resources.')
    if len(sys.argv) == 2 and sys.argv[1] == 'cleanup':
        if (stack.PRIVATE / 'owner.json').exists():
            stack.check_local_engine()
            stack.destroy(stack.settings()['BUILDPRO_PROJECT'])
        return
    stack.prepare(8443)
    stack.check_local_engine()
    stack.compose('config', '--quiet')
    print('PASS: docker compose config --quiet')
    stack.compose('--profile', 'operations', 'build', timeout=900)
    stack.compose('up', '-d', '--wait', '--wait-timeout', '120', 'postgres')
    stack.operation('migrate')
    stack.operation('migrate')  # Harmless reapplication/upgrade to current head.
    stack.operation('seed-graduation')
    stack.operation('status')
    stack.compose('up', '-d', '--wait', '--wait-timeout', '180')
    stack.health()
    showcase_command = [sys.executable, '-B', 'scripts/docker/showcase_seed.py']
    first_showcase = stack.run(showcase_command, capture=True, timeout=600)
    verify_showcase_initial_seed(first_showcase)
    print('PASS: live Docker showcase seed created six isolated accounts and populated the API workflow.')
    # Ten actor logins per pass share the API source quota (20 attempts/minute); let the first window expire.
    time.sleep(61)
    second_showcase = stack.run(showcase_command, capture=True, timeout=600)
    verify_showcase_replay(second_showcase)
    print('PASS: live Docker showcase rerun reused all accounts and records without creating duplicates.')
    stack.mobile_smoke()
    negatives()
    # Browser owns restart/keys/cookie persistence experiment; no duplicate Android job.
    stack.run(['node', 'web/e2e/docker-stack.mjs'], timeout=420)
    inspect_images()
    print('PASS: disposable Docker end-to-end smoke completed.')


if __name__ == '__main__':
    try:
        main()
    except ValueError as error:
        print('FAIL: ' + str(error), file=sys.stderr)
        sys.exit(1)
    except (OSError, KeyError, AssertionError, subprocess.SubprocessError):
        print('FAIL: disposable Docker CI did not complete; credential-bearing diagnostics suppressed.', file=sys.stderr)
        sys.exit(1)
