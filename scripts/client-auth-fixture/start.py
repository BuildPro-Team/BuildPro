"""Start a test-only HTTPS backend for the Android emulator on a fresh CI service.
No connection values, credentials, private keys or request bodies are printed.
"""
import base64
import json
import os
from pathlib import Path
import secrets
import ssl
import subprocess
import time
import urllib.request
import urllib.error
from collections import Counter

repo = Path(__file__).resolve().parents[2]
if os.environ.get('GITHUB_ACTIONS') != 'true':
    raise SystemExit('This fixture requires the isolated GitHub Actions service container.')
os.umask(0o077)
container = os.environ.get('BUILDPRO_POSTGRES_SERVICE_ID', '')
if not container or not all(ch in '0123456789abcdef' for ch in container):
    raise SystemExit('Missing isolated service identity.')
info = json.loads(subprocess.check_output(['docker', 'inspect', container]))[0]
ports = info['NetworkSettings']['Ports'].get('5432/tcp', [])
assert info['State']['Running'] and info['Config']['Image'].startswith('postgres:18')
assert any(x['HostIp'] == '127.0.0.1' and x['HostPort'] == '55418' for x in ports)
assert 'POSTGRES_DB=buildpro_test_clients18' in info['Config']['Env']
assert 'POSTGRES_USER=buildpro_test' in info['Config']['Env']
data = subprocess.check_output(['docker', 'exec', container, 'psql', '-U', 'buildpro_test', '-d', 'buildpro_test_clients18', '-AtX', '-c', 'SHOW data_directory'], text=True).strip()
root = Path(os.environ['RUNNER_TEMP']) / 'buildpro-clients18'
root.mkdir(mode=0o700, exist_ok=False)
def run(*args, **kwargs):
    subprocess.run(args, check=True, timeout=300, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, **kwargs)
run('openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-days', '1', '-subj', '/CN=BuildPro disposable CI CA', '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign', '-addext', 'subjectKeyIdentifier=hash', '-keyout', str(root/'ca.key'), '-out', str(root/'ca.pem'))
run('openssl', 'req', '-newkey', 'rsa:2048', '-nodes', '-subj', '/CN=localhost', '-keyout', str(root/'server.key'), '-out', str(root/'server.csr'))
(root/'server.ext').write_text('basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectKeyIdentifier=hash\nauthorityKeyIdentifier=keyid:always\nsubjectAltName=DNS:localhost,IP:127.0.0.1,IP:10.0.2.2\n')
run('openssl', 'x509', '-req', '-in', str(root/'server.csr'), '-CA', str(root/'ca.pem'), '-CAkey', str(root/'ca.key'), '-CAcreateserial', '-days', '1', '-extfile', str(root/'server.ext'), '-out', str(root/'server.pem'))
# Ensure this disposable chain satisfies strict RFC 5280 checks required by
# modern Python/OpenSSL clients; never weaken the TLS verification policy.
run('openssl', 'verify', '-x509_strict', '-purpose', 'sslserver', '-verify_ip', '127.0.0.1',
    '-CAfile', str(root/'ca.pem'), str(root/'server.pem'))
run('openssl', 'verify', '-x509_strict', '-purpose', 'sslserver', '-verify_ip', '10.0.2.2',
    '-CAfile', str(root/'ca.pem'), str(root/'server.pem'))
run('openssl', 'verify', '-x509_strict', '-purpose', 'sslserver', '-verify_hostname', 'localhost',
    '-CAfile', str(root/'ca.pem'), str(root/'server.pem'))
def account(email):
    return {'email': email, 'password': secrets.token_urlsafe(32)}

accounts = {
    'android': account('android-fixture@buildpro.test'),
    'manager': account('catalog-manager@buildpro.test'),
    'siteEngineer': account('catalog-engineer@buildpro.test'),
    'procurementOfficer': account('catalog-procurement@buildpro.test'),
    'supplier': account('catalog-supplier@buildpro.test'),
    'supplierTwo': account('catalog-supplier-two@buildpro.test'),
    'systemAdministrator': account('catalog-administrator@buildpro.test'),
    'multiRole': account('catalog-multirole@buildpro.test'),
}
fixture = {
    'disposableDatabase': 'buildpro_test_clients18',
    'email': accounts['android']['email'],
    'password': accounts['android']['password'],
    'accounts': accounts,
}
(root/'fixture.json').write_text(json.dumps(fixture))
defines = {
    'BUILDPRO_E2E_API': 'https://10.0.2.2:55518',
    'BUILDPRO_E2E_DISPOSABLE': 'buildpro_test_clients18',
    'BUILDPRO_E2E_EMAIL': fixture['email'],
    'BUILDPRO_E2E_PASSWORD': fixture['password'],
    'BUILDPRO_E2E_CA_BASE64': base64.b64encode((root/'ca.pem').read_bytes()).decode('ascii'),
}
for key, account_value in accounts.items():
    prefix = 'BUILDPRO_E2E_CATALOG_' + key.upper()
    defines[prefix + '_EMAIL'] = account_value['email']
    defines[prefix + '_PASSWORD'] = account_value['password']
(root/'defines.json').write_text(json.dumps(defines))
for file in root.iterdir():
    file.chmod(0o600)
env = os.environ.copy()
connection = 'Host=127.0.0.1;Port=55418;Database=buildpro_test_clients18;Username=buildpro_test;Include Error Detail=false'
env.update(BUILDPRO_CLIENT_FIXTURE_CONNECTION=connection, BUILDPRO_CLIENT_FIXTURE_DATA_DIRECTORY=data, BUILDPRO_CLIENT_FIXTURE_FILE=str(root/'fixture.json'))
run('dotnet', 'run', '--project', str(repo/'scripts/client-auth-fixture/ClientAuthFixture.csproj'), '-c', 'Release', env=env, cwd=repo)
run('dotnet', 'build', str(repo/'backend/src/BuildPro.Api/BuildPro.Api.csproj'), '-c', 'Release', env=env, cwd=repo)
env.update(ASPNETCORE_ENVIRONMENT='Testing', ASPNETCORE_URLS='https://127.0.0.1:55518')
env['ConnectionStrings__BuildPro'] = connection
env['Kestrel__Certificates__Default__Path'] = str(root/'server.pem')
env['Kestrel__Certificates__Default__KeyPath'] = str(root/'server.key')
env['Authentication__DataProtectionKeyPath'] = str(root/'protection-keys')
log = open(root/'backend.log', 'wb')
process = subprocess.Popen(['dotnet', str(repo/'backend/src/BuildPro.Api/bin/Release/net10.0/BuildPro.Api.dll')], cwd=repo, env=env, stdout=log, stderr=log)
(root/'backend.pid').write_text(str(process.pid))
context = ssl.create_default_context(cafile=str(root/'ca.pem'))
# Print only fixed categories and numeric HTTP statuses; never raw exceptions,
# response bodies, backend logs, URLs, private paths or credentials.
readiness = Counter()

def safe_readiness_summary():
    return json.dumps(dict(sorted(readiness.items())), sort_keys=True)

for attempt in range(60):
    if process.poll() is not None:
        print('FIXTURE: API process exited before readiness; HTTP probe categories ' + safe_readiness_summary())
        raise SystemExit('Disposable API startup failed; credential-bearing diagnostics suppressed.')
    try:
        with urllib.request.urlopen('https://127.0.0.1:55518/api/v1/health', context=context, timeout=2) as response:
            if response.status == 200:
                break
            readiness['http_non_200'] += 1
    except urllib.error.HTTPError as failure:
        if 100 <= failure.code <= 599:
            readiness['http_' + str(failure.code)] += 1
        else:
            readiness['http_invalid_status'] += 1
    except (ssl.SSLError, ssl.CertificateError):
        readiness['tls_error'] += 1
    except urllib.error.URLError as failure:
        if isinstance(failure.reason, ssl.SSLError):
            readiness['tls_error'] += 1
        elif isinstance(failure.reason, ConnectionRefusedError):
            readiness['connection_refused'] += 1
        elif isinstance(failure.reason, TimeoutError):
            readiness['connection_timeout'] += 1
        else:
            readiness['network_error'] += 1
    except (TimeoutError, ConnectionError):
        readiness['connection_error'] += 1
    except OSError:
        readiness['os_error'] += 1
    time.sleep(1)
else:
    print('FIXTURE: API still alive=' + str(process.poll() is None) +
          '; HTTP probe categories ' + safe_readiness_summary())
    process.terminate()
    raise SystemExit('Disposable HTTPS fixture did not become ready.')
with open(os.environ['GITHUB_ENV'], 'a') as output:
    output.write(f'BUILDPRO_E2E_DEFINES={root / "defines.json"}\n')
    output.write(f'BUILDPRO_LIVE_FIXTURE_FILE={root / "fixture.json"}\n')
    output.write(f'BUILDPRO_LIVE_CA_FILE={root / "ca.pem"}\n')
    output.write(f'BUILDPRO_WEB_TLS_CERT={root / "server.pem"}\n')
    output.write(f'BUILDPRO_WEB_TLS_KEY={root / "server.key"}\n')
    output.write('BUILDPRO_API_ORIGIN=https://127.0.0.1:55518\n')
    output.write(f'BUILDPRO_API_CA={root / "ca.pem"}\n')
print('PASS: isolated PostgreSQL owner/version/container mapping verified; synthetic HTTPS fixture ready.')
