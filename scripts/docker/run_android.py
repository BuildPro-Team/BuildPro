"""One actual Flutter Android APK against an ownership-checked Docker demo stack.

No Flutter production trust changes; this test passes a disposable CA only to
its explicit integration-test HTTP client and routes localhost via adb reverse.
"""
import base64
import importlib.util
import json
import os
from pathlib import Path
import signal
import subprocess

import stack

REPO = Path(__file__).resolve().parents[2]
RUNNER = REPO / 'scripts' / 'client-auth-fixture' / 'run_android.py'
spec = importlib.util.spec_from_file_location('buildpro_native_runner', RUNNER)
native = importlib.util.module_from_spec(spec)
spec.loader.exec_module(native)


def validate_docker_identity(values, identity):
    if (values.get('BUILDPRO_BIND_ADDRESS') != '127.0.0.1' or
            values.get('BUILDPRO_HTTPS_PORT') != '8443' or
            not values.get('BUILDPRO_PROJECT', '').startswith('buildpro-docker-')):
        raise ValueError('Native test requires the locally bound owned Docker HTTPS demo.')
    if (identity.get('email') != 'docker-demo@buildpro.test' or
            not isinstance(identity.get('password'), str) or
            len(identity['password']) < 32):
        raise ValueError('Expected a strong synthetic Docker-only user identity.')


def make_defines(values, identity, ca_bytes):
    validate_docker_identity(values, identity)
    if not ca_bytes.startswith(b'-----BEGIN CERTIFICATE-----'):
        raise ValueError('Missing disposable public Docker CA.')
    return {
        'BUILDPRO_E2E_DISPOSABLE': 'buildpro_test_docker_native',
        'BUILDPRO_E2E_API': 'https://localhost:8443',
        'BUILDPRO_E2E_EMAIL': identity['email'],
        'BUILDPRO_E2E_PASSWORD': identity['password'],
        'BUILDPRO_E2E_CA_BASE64': base64.b64encode(ca_bytes).decode('ascii'),
    }


def main():
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise ValueError('This verification requires isolated GitHub Actions resources.')
    values = stack.settings()
    stack.check_local_engine()
    stack.ownership()
    stack.health()
    identity = json.loads((stack.PRIVATE / 'demo-identity.json').read_text())
    payload = make_defines(values, identity, (stack.PRIVATE / 'ca.crt').read_bytes())
    fixture_path = stack.PRIVATE / 'native-defines.json'
    if fixture_path.exists():
        raise ValueError('Refusing to replace a previous private Android test fixture.')
    path = stack.private_file('native-defines.json', json.dumps(payload))
    if path.stat().st_mode & 0o077:
        raise ValueError('Private native fixture permissions are not restrictive.')
    password = identity['password']
    env = native.build_environment(path)
    received = 0

    def on_signal(number, _frame):
        nonlocal received
        received = number

    for number in (signal.SIGINT, signal.SIGTERM):
        signal.signal(number, on_signal)
    reverse_owned = False
    try:
        if not native.wait_for_android(env, interrupted=lambda: received):
            native.native_diagnostics(env, password)
            return 128 + received if received else 2
        if not native.native_diagnostics(env, password):
            raise ValueError('Android API 35 emulator is not ready.')
        listing = subprocess.run(
            ['adb', '-s', 'emulator-5554', 'reverse', '--list'],
            capture_output=True, text=True, timeout=8, check=True,
        )
        if 'tcp:8443' in listing.stdout:
            raise ValueError('Refusing to replace an existing Android reverse port.')
        subprocess.run(
            ['adb', '-s', 'emulator-5554', 'reverse', 'tcp:8443', 'tcp:8443'],
            capture_output=True, timeout=8, check=True,
        )
        reverse_owned = True
        listing = subprocess.run(
            ['adb', '-s', 'emulator-5554', 'reverse', '--list'],
            capture_output=True, text=True, timeout=8, check=True,
        )
        if 'tcp:8443 tcp:8443' not in listing.stdout:
            raise ValueError('Android-to-local-Docker reverse route is unavailable.')
        print('PASS: owned Android reverse HTTPS route configured; no TLS bypass.')
        command = [
            'flutter', 'test', 'integration_test/docker_e2e_test.dart',
            '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose',
            f'--dart-define-from-file={path}',
        ]
        code = native.run_command(
            command, cwd=REPO / 'mobile', env=env, password=password,
            label='actual Flutter Android against Docker HTTPS', timeout=900,
            interrupted=lambda: received, require_test_pass=True,
            isolate_diagnostic=lambda emit, expected_forward, phase: native.native_isolate_liveness(
                env, emit=emit, expected_forward=expected_forward, phase=phase),
        )
        native.native_diagnostics(env, password)
        return code
    finally:
        if reverse_owned:
            subprocess.run(
                ['adb', '-s', 'emulator-5554', 'reverse', '--remove', 'tcp:8443'],
                capture_output=True, timeout=8, check=False,
            )
        path.unlink(missing_ok=True)


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (ValueError, OSError, subprocess.SubprocessError, AssertionError, KeyError):
        print('FAIL: native Docker test precondition or transport failed; private diagnostics suppressed.')
        raise SystemExit(1)
