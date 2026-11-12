"""Compose the existing verified CI auth fixture with isolated Project test users.
The common seeder remains unchanged for parallel Material Catalog work.
"""
import json
import os
from pathlib import Path
import subprocess

repo = Path(__file__).resolve().parents[2]
if os.environ.get('GITHUB_ACTIONS') != 'true':
    raise SystemExit('The native Project fixture requires the isolated CI service.')
os.umask(0o077)
subprocess.run(['python3', str(repo/'scripts/client-auth-fixture/start.py')], check=True, cwd=repo)
root = Path(os.environ['RUNNER_TEMP'])/'buildpro-clients18'
assert root.stat().st_uid == os.getuid() and root.stat().st_mode & 0o077 == 0
for name in ('fixture.json', 'defines.json'):
    assert (root/name).stat().st_uid == os.getuid() and (root/name).stat().st_mode & 0o077 == 0
container = os.environ.get('BUILDPRO_POSTGRES_SERVICE_ID', '')
assert container and all(ch in '0123456789abcdef' for ch in container)
info = json.loads(subprocess.check_output(['docker', 'inspect', container]))[0]
assert info['State']['Running'] and info['Config']['Image'].startswith('postgres:18')
assert any(item['HostIp'] == '127.0.0.1' and item['HostPort'] == '55418' for item in info['NetworkSettings']['Ports'].get('5432/tcp', []))
assert 'POSTGRES_DB=buildpro_test_clients18' in info['Config']['Env'] and 'POSTGRES_USER=buildpro_test' in info['Config']['Env']
data = subprocess.check_output(['docker', 'exec', container, 'psql', '-U', 'buildpro_test', '-d', 'buildpro_test_clients18', '-AtX', '-c', 'SHOW data_directory'], text=True).strip()
env = os.environ.copy()
env.update(BUILDPRO_CLIENT_FIXTURE_CONNECTION='Host=127.0.0.1;Port=55418;Database=buildpro_test_clients18;Username=buildpro_test;Include Error Detail=false',
           BUILDPRO_CLIENT_FIXTURE_DATA_DIRECTORY=data, BUILDPRO_CLIENT_FIXTURE_FILE=str(root/'fixture.json'))
original_envelope = json.loads((root/'fixture.json').read_text())
result = subprocess.run(['dotnet', 'run', '--project', str(repo/'scripts/project-mobile-fixture/ProjectMobileFixture.csproj'), '-c', 'Release'], cwd=repo, env=env, timeout=300, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
if result.returncode:
    raise SystemExit('Native Project fixture setup failed; credential-bearing diagnostics suppressed.')
fixture = json.loads((root/'fixture.json').read_text())
assert all(fixture[key] == value for key, value in original_envelope.items())
# Exercise actual reused-state rejection before native commands, under the same
# verified disposable service ownership proof. Never rerun the common seeder.
query = 'SELECT (SELECT count(*) FROM users), (SELECT count(*) FROM organizations), (SELECT count(*) FROM roles), (SELECT count(*) FROM user_roles), (SELECT count(*) FROM projects), (SELECT count(*) FROM project_members)'
def state_counts():
    return subprocess.check_output(['docker', 'exec', container, 'psql', '-U', 'buildpro_test', '-d', 'buildpro_test_clients18', '-AtX', '-c', query])
before_file = (root/'fixture.json').read_bytes()
before_rows = state_counts()
reused = subprocess.run(['dotnet', str(repo/'scripts/project-mobile-fixture/bin/Release/net10.0/ProjectMobileFixture.dll')], cwd=repo, env=env, timeout=60, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
assert reused.returncode != 0, 'Reused Project fixture was accepted.'
assert (root/'fixture.json').read_bytes() == before_file and state_counts() == before_rows, 'Rejected reuse changed fixture state.'
print('PASS: Project extension preserved common envelope; actual reused state rejected without changes.')
defines = json.loads((root/'defines.json').read_text())
for role in ('engineer', 'procurement', 'supplier', 'administrator', 'foreign'):
    defines['BUILDPRO_E2E_' + role.upper() + '_EMAIL'] = fixture[role + 'Email']
(root/'defines.json').write_text(json.dumps(defines)); (root/'defines.json').chmod(0o600)
print('PASS: additive native Project fixture; verified PostgreSQL 18 container/owner/target, synthetic roles and private defines.')
