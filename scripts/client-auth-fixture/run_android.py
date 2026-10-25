"""Run native integration checks without emitting ephemeral credential values."""
import json
import os
from pathlib import Path
import re
import subprocess

repo = Path(__file__).resolve().parents[2]
path = Path(os.environ['BUILDPRO_E2E_DEFINES'])
assert path.stat().st_mode & 0o077 == 0
fixture = json.loads(path.read_text())
assert fixture['BUILDPRO_E2E_DISPOSABLE'] == 'buildpro_test_clients18'
commands = [
    ['flutter', 'test', 'integration_test/secure_storage_test.dart', '-d', 'emulator-5554'],
    ['flutter', 'test', 'integration_test/authentication_e2e_test.dart', '-d', 'emulator-5554', f'--dart-define-from-file={path}'],
]
for command in commands:
    result = subprocess.run(command, cwd=repo/'mobile', stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    # Native test failures can include EditableText diagnostics. Never echo the
    # random fixture password or a canonical opaque credential in those logs.
    safe = result.stdout.replace(fixture['BUILDPRO_E2E_PASSWORD'], '[REDACTED]')
    safe = re.sub(r'(?<![A-Za-z0-9_-])[A-Za-z0-9_-]{43}(?![A-Za-z0-9_-])', '[REDACTED-CREDENTIAL]', safe)
    if result.returncode:
        print(safe)
        raise SystemExit(result.returncode)
    print(f'PASS: {command[2]} (Android emulator, real platform integration).')
