"""Bounded native checks with streaming, credential-redacted diagnostics.

Only explicitly selected synthetic fixtures are accepted. No TLS settings are
changed here; the test client still validates its disposable CA and hostname.
"""
import base64
import json
import os
from pathlib import Path
import queue
import re
import signal
import subprocess
import threading
import time
from urllib.parse import quote


def redact(line, password):
    line = re.sub(r'\x1b\[[0-?]*[ -/]*[@-~]', '', line)
    if any(marker in line.lower() for marker in ('dart-defines=', '-dbuildpro_e2e_', 'authorization:', 'set-cookie:')):
        return '[credential-bearing diagnostic line suppressed]'
    for value in (password, quote(password, safe=''), base64.b64encode(password.encode()).decode(),
                  base64.b64encode(('BUILDPRO_E2E_PASSWORD=' + password).encode()).decode()):
        if value:
            line = line.replace(value, '[REDACTED]')
    line = re.sub(r'[A-Za-z0-9._+%-]+@buildpro\.test', '[SYNTHETIC-IDENTITY]', line)
    return re.sub(r'(?<![A-Za-z0-9_-])[A-Za-z0-9_-]{43}(?![A-Za-z0-9_-])', '[REDACTED-CREDENTIAL]', line)


def stop_owned_process(process):
    # Each command owns a new process group; never signal a shared adb/emulator.
    if process.poll() is not None:
        return
    try:
        os.killpg(process.pid, signal.SIGTERM)
        process.wait(timeout=3)
    except subprocess.TimeoutExpired:
        os.killpg(process.pid, signal.SIGKILL)
        process.wait(timeout=3)
    except ProcessLookupError:
        pass


def run_command(command, *, cwd, env, password, label, timeout, interrupted=lambda: 0,
                emit=lambda line: print(line, flush=True), heartbeat=30):
    process = subprocess.Popen(command, cwd=cwd, env=env, stdout=subprocess.PIPE,
                               stderr=subprocess.STDOUT, text=True, encoding='utf-8',
                               errors='replace', bufsize=1, start_new_session=True)
    lines = queue.Queue()

    def read_output():
        try:
            for line in process.stdout:
                lines.put(redact(line.rstrip(), password))
        finally:
            lines.put(None)

    reader = threading.Thread(target=read_output, daemon=True)
    reader.start()
    started = last_progress = time.monotonic()
    ended = False
    emit(f'START: {label}; command deadline {timeout}s')
    try:
        while True:
            received = interrupted()
            if received:
                emit(f'INTERRUPTED: {label}; signal {received}. No pass recorded.')
                return 128 + received
            elapsed = time.monotonic() - started
            if elapsed >= timeout:
                emit(f'TIMEOUT: {label}; command deadline exceeded. No pass recorded.')
                return 124
            try:
                line = lines.get(timeout=.25)
                if line is None:
                    ended = True
                else:
                    emit(line)
            except queue.Empty:
                pass
            if ended and process.poll() is not None:
                code = process.wait()
                emit(f'{"PASS" if code == 0 else "FAIL"}: {label}; exit {code}; elapsed {int(elapsed)}s')
                return code
            if time.monotonic() - last_progress >= heartbeat:
                emit(f'RUNNING: {label}; elapsed {int(elapsed)}s')
                last_progress = time.monotonic()
    finally:
        stop_owned_process(process)
        reader.join(timeout=1)
        if not reader.is_alive():
            process.stdout.close()


def build_environment(path):
    # This private per-fixture Gradle home overrides the large template budgets;
    # no project file, SDK pin, user's Gradle home or global tool is modified.
    home = path.parent / 'android-test-gradle'
    home.mkdir(mode=0o700, exist_ok=True)
    properties = home / 'gradle.properties'
    properties.write_text('org.gradle.jvmargs=-Xmx2048m -XX:MaxMetaspaceSize=768m -XX:ReservedCodeCacheSize=256m -Dfile.encoding=UTF-8\n'
                          'org.gradle.workers.max=2\norg.gradle.daemon=false\n'
                          'kotlin.compiler.execution.strategy=in-process\n')
    properties.chmod(0o600)
    env = os.environ.copy()
    env.update(GRADLE_USER_HOME=str(home), TERM='dumb', NO_COLOR='1')
    return env


def main():
    repo = Path(__file__).resolve().parents[2]
    path = Path(os.environ['BUILDPRO_E2E_DEFINES']).resolve()
    assert path.is_file() and path.stat().st_uid == os.getuid() and path.stat().st_mode & 0o077 == 0
    assert path.parent.stat().st_uid == os.getuid() and path.parent.stat().st_mode & 0o077 == 0
    fixture = json.loads(path.read_text())
    assert fixture['BUILDPRO_E2E_DISPOSABLE'] == 'buildpro_test_clients18'
    assert fixture['BUILDPRO_E2E_API'] == 'https://10.0.2.2:55518'
    assert fixture['BUILDPRO_E2E_EMAIL'].endswith('@buildpro.test')
    password = fixture['BUILDPRO_E2E_PASSWORD']
    assert isinstance(password, str) and len(password) >= 32
    received = 0

    def on_signal(number, _frame):
        nonlocal received
        received = number

    for number in (signal.SIGTERM, signal.SIGINT):
        signal.signal(number, on_signal)
    env = build_environment(path)
    commands = [
        ('secure-storage integration', 720, ['flutter', 'test', 'integration_test/secure_storage_test.dart', '-d', 'emulator-5554', '--reporter', 'expanded']),
        ('real HTTPS authentication integration', 480, ['flutter', 'test', 'integration_test/authentication_e2e_test.dart', '-d', 'emulator-5554', '--reporter', 'expanded', f'--dart-define-from-file={path}']),
        ('real HTTPS Project integration', 720, ['flutter', 'test', 'integration_test/projects_e2e_test.dart', '-d', 'emulator-5554', '--reporter', 'expanded', f'--dart-define-from-file={path}']),
    ]
    for label, timeout, command in commands:
        code = run_command(command, cwd=repo/'mobile', env=env, password=password,
                           label=label, timeout=timeout, interrupted=lambda: received)
        if code:
            return code
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
