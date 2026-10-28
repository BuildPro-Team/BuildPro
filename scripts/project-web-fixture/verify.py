"""Real Web/API check against an explicitly verified, private PostgreSQL 18 cluster.

Creates a fresh database; never resets an existing database or changes system trust.
All process output that could include configuration or credentials stays private.
"""
import argparse
import json
import os
from pathlib import Path
import secrets
import signal
import ssl
import subprocess
import tempfile
import time
import urllib.request

parser = argparse.ArgumentParser()
parser.add_argument('--cluster-proof', required=True, type=Path)
parser.add_argument('--dotnet', required=True, type=Path)
parser.add_argument('--certutil', required=True, type=Path)
parser.add_argument('--browsers', required=True, type=Path)
args = parser.parse_args()
os.umask(0o077)
repo = Path(__file__).resolve().parents[2]
proof = json.loads(args.cluster_proof.read_text())
data = Path(proof['data']).resolve(); socket = Path(proof['socket']).resolve()
assert data.is_relative_to(repo/'artifacts') and args.cluster_proof.resolve() == data.parent/'verified.json'
for directory in (data, socket):
    assert directory.stat().st_uid == os.getuid() and directory.stat().st_mode & 0o077 == 0
assert (data / 'PG_VERSION').read_text().strip() == '18'
assert (data / 'postmaster.pid').exists(), 'Start the explicitly selected private cluster first.'
env = os.environ.copy()
# Do not inherit unknown test database targets.
for key in ('BUILDPRO_TEST_CONNECTION_STRING', 'BUILDPRO_MIGRATIONS_CONNECTION_STRING', 'PGPASSWORD', 'PGSERVICE'):
    env.pop(key, None)
env.update(PGHOST=str(socket), PGPORT=str(proof['port']), PGUSER=proof['owner'], PGDATABASE='postgres')
def sql(statement, database='postgres'):
    return subprocess.check_output(['psql', '-XAt', '-v', 'ON_ERROR_STOP=1', '-d', database, '-c', statement], env=env, text=True, stderr=subprocess.PIPE).strip()
assert sql("SELECT current_setting('data_directory'), current_setting('server_version_num')::int/10000, current_setting('listen_addresses'), current_user") == f"{data}|18||{proof['owner']}"
assert sql("SELECT pg_get_userbyid(datdba)=current_user FROM pg_database WHERE datname=current_database()") == 't'
root = Path(tempfile.mkdtemp(prefix='project-web-', dir=repo/'artifacts'))
database = 'buildpro_test_projects22_web_' + secrets.token_hex(6)
processes = []
created = False
def run(command, **kwargs):
    subprocess.run(command, check=True, timeout=300, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, **kwargs)
def start(command, runtime, name, cwd):
    with open(root/(name + '.log'), 'wb') as log:
        process = subprocess.Popen(command, cwd=cwd, env=runtime, stdout=log, stderr=log, start_new_session=True)
    processes.append(process)
    return process
def ready(url, ca, process):
    context = ssl.create_default_context(cafile=str(ca))
    for _ in range(60):
        assert process.poll() is None, 'Fixture process exited; private diagnostics suppressed.'
        try:
            with urllib.request.urlopen(url, context=context, timeout=2) as response:
                if response.status == 200: return
        except OSError: pass
        time.sleep(1)
    raise RuntimeError('Trusted HTTPS fixture did not become ready.')
try:
    sql(f'CREATE DATABASE "{database}"'); created = True
    assert sql("SELECT pg_get_userbyid(datdba)=current_user FROM pg_database WHERE datname=current_database()", database) == 't'
    run(['openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-days', '1', '-subj', '/CN=BuildPro disposable Web CA', '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign', '-keyout', str(root/'ca.key'), '-out', str(root/'ca.pem')])
    run(['openssl', 'req', '-newkey', 'rsa:2048', '-nodes', '-subj', '/CN=localhost', '-keyout', str(root/'server.key'), '-out', str(root/'server.csr')])
    (root/'server.ext').write_text('basicConstraints=critical,CA:FALSE\nauthorityKeyIdentifier=keyid,issuer\nsubjectKeyIdentifier=hash\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=DNS:localhost,IP:127.0.0.1\n')
    run(['openssl', 'x509', '-req', '-in', str(root/'server.csr'), '-CA', str(root/'ca.pem'), '-CAkey', str(root/'ca.key'), '-CAcreateserial', '-days', '1', '-extfile', str(root/'server.ext'), '-out', str(root/'server.pem')])
    fixture = root/'fixture.json'
    fixture.write_text(json.dumps({'password': secrets.token_urlsafe(32), 'disposableDatabase': database}))
    profile = root/'firefox'; profile.mkdir(mode=0o700)
    run([str(args.certutil.resolve()), '-N', '-d', 'sql:' + str(profile), '--empty-password'])
    run([str(args.certutil.resolve()), '-A', '-d', 'sql:' + str(profile), '-n', 'BuildPro disposable Web CA', '-t', 'C,,', '-i', str(root/'ca.pem')])
    runtime = env.copy()
    sdk = args.dotnet.resolve()
    runtime.update(DOTNET_ROOT=str(sdk.parent), DOTNET_CLI_HOME=str(repo/'artifacts/dotnet-home'), DOTNET_NOLOGO='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    runtime['NUGET_PACKAGES'] = str(Path.home()/'.nuget/packages')
    runtime['PATH'] = str(sdk.parent) + os.pathsep + runtime['PATH']
    connection = f"Host={socket};Port={proof['port']};Database={database};Username={proof['owner']};Include Error Detail=false"
    runtime.update(BUILDPRO_PROJECT_FIXTURE_CONNECTION=connection, BUILDPRO_PROJECT_FIXTURE_DATABASE=database,
                   BUILDPRO_PROJECT_FIXTURE_SOCKET=str(socket), BUILDPRO_PROJECT_FIXTURE_DATA_DIRECTORY=str(data), BUILDPRO_PROJECT_FIXTURE_FILE=str(fixture))
    run([str(sdk), 'build', str(repo/'scripts/project-web-fixture/ProjectWebFixture.csproj'), '-c', 'Release', '-p:NuGetAudit=false'], cwd=repo, env=runtime)
    run([str(sdk), str(repo/'scripts/project-web-fixture/bin/Release/net10.0/ProjectWebFixture.dll')], cwd=repo, env=runtime)
    run([str(sdk), 'build', str(repo/'backend/src/BuildPro.Api/BuildPro.Api.csproj'), '-c', 'Release', '-p:NuGetAudit=false'], cwd=repo, env=runtime)
    runtime.update(ASPNETCORE_ENVIRONMENT='Testing', ASPNETCORE_URLS='https://127.0.0.1:55522',
                   ConnectionStrings__BuildPro=connection, Kestrel__Certificates__Default__Path=str(root/'server.pem'),
                   Kestrel__Certificates__Default__KeyPath=str(root/'server.key'), Authentication__DataProtectionKeyPath=str(root/'keys'))
    api = start([str(sdk), str(repo/'backend/src/BuildPro.Api/bin/Release/net10.0/BuildPro.Api.dll')], runtime, 'api', repo)
    ready('https://127.0.0.1:55522/api/v1/health', root/'ca.pem', api)
    runtime.update(BUILDPRO_API_ORIGIN='https://127.0.0.1:55522', BUILDPRO_API_CA=str(root/'ca.pem'),
                   BUILDPRO_WEB_TLS_CERT=str(root/'server.pem'), BUILDPRO_WEB_TLS_KEY=str(root/'server.key'))
    web = start(['npm', 'run', 'preview', '--', '--host', '127.0.0.1', '--port', '5182', '--strictPort'], runtime, 'web', repo/'web')
    ready('https://localhost:5182', root/'ca.pem', web)
    runtime.update(BUILDPRO_LIVE_WEB_ORIGIN='https://localhost:5182', BUILDPRO_LIVE_FIREFOX_PROFILE=str(profile), BUILDPRO_LIVE_FIXTURE_FILE=str(fixture), PLAYWRIGHT_BROWSERS_PATH=str(args.browsers.resolve()), BUILDPRO_LIVE_ARTIFACTS=str(root))
    result = subprocess.run(['npm', 'run', 'test:projects:live'], cwd=repo/'web', env=runtime, timeout=300)
    if result.returncode: raise RuntimeError('Real Project browser verification failed.')
    print('PASS: verified private PostgreSQL 18 ownership/isolation; fresh database; trusted TLS on both hops; real Project browser workflow.')
finally:
    for process in reversed(processes):
        os.killpg(process.pid, signal.SIGTERM)
        try: process.wait(timeout=15)
        except subprocess.TimeoutExpired: os.killpg(process.pid, signal.SIGKILL); process.wait()
    # Only this run's fresh database is eligible for deletion, after all clients stop.
    if created:
        assert sql("SELECT current_setting('data_directory'), current_user") == f"{data}|{proof['owner']}"
        assert sql("SELECT pg_get_userbyid(datdba)=current_user FROM pg_database WHERE datname=current_database()", database) == 't'
        sql(f'DROP DATABASE "{database}" WITH (FORCE)')
