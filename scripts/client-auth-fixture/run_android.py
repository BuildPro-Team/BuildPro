"""Bounded native checks with streaming, credential-redacted diagnostics.

Only explicitly selected synthetic fixtures are accepted. No TLS settings are
changed here; the test client still validates its disposable CA and hostname.
"""
import base64
import json
import os
from pathlib import Path
import codecs
import re
import signal
import subprocess
import selectors
import shutil
import time
from urllib.parse import quote


ADB_PROBE_TIMEOUT = 2
EARLY_DIAGNOSTIC_RESERVE = 10
VM_SERVICE_FORWARD = re.compile(
    r'\bForwarded host port ([0-9]{1,5}) to device port ([0-9]{1,5}) for VM Service\b'
)


def redact(line, password):
    line = re.sub(r'\x1b\[[0-?]*[ -/]*[@-~]', '', line)
    if any(marker in line.lower() for marker in ('dart-defines=', 'dartdefines=', '--dart-define=', '--dart-define-from-file', '-dbuildpro_e2e_', 'authorization:', 'set-cookie:')):
        return '[credential-bearing diagnostic line suppressed]'
    passwords = {'BUILDPRO_E2E_PASSWORD': password} if isinstance(password, str) else password
    for key, secret in passwords.items():
        for value in (base64.b64encode(f'{key}={secret}'.encode()).decode(),
                      base64.b64encode(secret.encode()).decode(), quote(secret, safe=''), secret):
            if value:
                line = line.replace(value, '[REDACTED]')
    line = re.sub(r'[A-Za-z0-9._+%-]+@buildpro\.test', '[SYNTHETIC-IDENTITY]', line)
    line = re.sub(r'(?:https?|wss?)://\S+', '[URL suppressed]', line)
    line = VM_SERVICE_FORWARD.sub('ADB forwarding established for VM Service [ports suppressed]', line)
    line = re.sub(r'\btcp:[0-9]+\b', 'tcp:[port suppressed]', line)
    # Flutter prints adb's dynamically assigned port alone on a verbose trace line.
    line = re.sub(r'^(\s*\[[ +0-9,.ms]*\]\s+)[0-9]{1,5}\s*$', r'\1[port suppressed]', line)
    return re.sub(r'(?<![A-Za-z0-9_-])[A-Za-z0-9_-]{43}(?![A-Za-z0-9_-])', '[REDACTED-CREDENTIAL]', line)


def process_identity(pid):
    try:
        fields = Path(f'/proc/{pid}/stat').read_text().rsplit(') ', 1)[1].split()
        return fields[0], int(fields[2]), int(fields[3]), int(fields[19])
    except (FileNotFoundError, ProcessLookupError):
        return None


class OwnedProcessGroup:
    """Pin the session leader until cleanup; never reap it before group signals.

    waitid(WNOWAIT) observes exit without freeing its PID/PGID for reuse. A live
    leader identity and both PGID/SID are checked before every group signal.
    Escaped sessions (for example a shared adb server) are never signalled.
    """
    def __init__(self, process):
        self.process = process
        self.identity = process_identity(process.pid)
        if self.identity is None or self.identity[1:3] != (process.pid, process.pid):
            raise RuntimeError('Cannot prove native command process-group ownership.')

    def exited(self):
        return os.waitid(os.P_PID, self.process.pid, os.WEXITED | os.WNOHANG | os.WNOWAIT) is not None

    def members(self):
        members = []
        for entry in Path('/proc').iterdir():
            if entry.name.isdigit():
                item = process_identity(int(entry.name))
                if item and item[0] not in ('Z', 'X') and item[1:3] == (self.process.pid, self.process.pid):
                    members.append(int(entry.name))
        return members

    def signal(self, number):
        anchor = process_identity(self.process.pid)
        if anchor is None or anchor[1:] != self.identity[1:]:
            raise RuntimeError('Native command anchor changed; refusing group signal.')
        try:
            os.killpg(self.process.pid, number)
        except ProcessLookupError:
            pass

    def stop(self, emit, grace=3):
        remaining = self.members()
        if remaining:
            emit(f'CLEANUP: native command has {len(remaining)} owned live process(es); sending TERM.')
            self.signal(signal.SIGTERM)
            deadline = time.monotonic() + grace
            while self.members() and time.monotonic() < deadline:
                time.sleep(.025)
            if self.members():
                emit('CLEANUP: owned processes exceeded TERM grace; sending KILL.')
                self.signal(signal.SIGKILL)
                deadline = time.monotonic() + 3
                while self.members() and time.monotonic() < deadline:
                    time.sleep(.025)
        clean = not self.members()
        try:
            self.process.wait(timeout=1)
        except subprocess.TimeoutExpired:
            clean = False
        return clean


def run_command(command, *, cwd, env, password, label, timeout, interrupted=lambda: 0,
                emit=lambda line: print(line, flush=True), heartbeat=30,
                isolate_diagnostic=None, isolate_diagnostic_after=30,
                isolate_diagnostic_interval=60,
                isolate_diagnostic_minimum_remaining=10, require_test_pass=False):
    process = subprocess.Popen(command, cwd=cwd, env=env, stdout=subprocess.PIPE,
                               stderr=subprocess.STDOUT, bufsize=0, start_new_session=True)
    group = OwnedProcessGroup(process)
    os.set_blocking(process.stdout.fileno(), False)
    selector = selectors.DefaultSelector()
    selector.register(process.stdout, selectors.EVENT_READ)
    decoder = codecs.getincrementaldecoder('utf-8')(errors='replace')
    pending = ''
    discarding = False
    test_passed = False

    isolate_discovery_started = None
    last_isolate_diagnostic = None
    expected_forward = None
    early_phases = set()

    def snapshot(phase=None):
        try:
            isolate_diagnostic(emit, expected_forward, phase)
        except Exception:
            if phase is None:
                emit('DIAGNOSTIC: bounded isolate liveness probes unavailable.')
            else:
                emit(f'DIAGNOSTIC: {phase}: bounded ADB probes unavailable.')

    def observe_progress(line):
        nonlocal expected_forward, isolate_discovery_started
        if match := VM_SERVICE_FORWARD.search(line):
            ports = tuple(int(port) for port in match.groups())
            expected_forward = ports if all(1 <= port <= 65535 for port in ports) else None
        if 'Finding the correct isolate with the integration test service extension' in line:
            isolate_discovery_started = time.monotonic()
        elif 'connected to test device, now awaiting test result' in line:
            isolate_discovery_started = None

        if isolate_diagnostic is None:
            return
        phase = None
        if 'Failed to start DDS' in line:
            phase = 'dds-start-failure'
        elif isolate_discovery_started is not None and 'VmServiceDisappearedException' in line:
            phase = 'isolate-discovery-failure'
        if (phase is not None and phase not in early_phases and not interrupted()
                and deadline - time.monotonic() > EARLY_DIAGNOSTIC_RESERVE):
            early_phases.add(phase)
            snapshot(phase)

    def record_test_pass(safe_line):
        nonlocal test_passed
        if re.fullmatch(r'\d+:\d+ \+1: All tests passed!', safe_line):
            test_passed = True

    def emit_diagnostic(line, *, record_pass=True):
        safe_line = redact(line.rstrip(), password)
        if record_pass:
            record_test_pass(safe_line)
        emit(safe_line)

    def drain(observe=True):
        nonlocal pending, discarding
        # Bound work even if a child continuously writes or keeps stdout open.
        for _ in range(16):
            try:
                chunk = os.read(process.stdout.fileno(), 4096)
            except BlockingIOError:
                return True
            if not chunk:
                return True
            pending += decoder.decode(chunk)
            while '\n' in pending:
                line, pending = pending.split('\n', 1)
                if not discarding:
                    emit_diagnostic(line, record_pass=observe)
                    if observe:
                        observe_progress(line)
                discarding = False
            if len(pending) > 65536:
                pending = ''
                discarding = True
                emit('[oversized diagnostic line suppressed]')
        return False

    def interruption_outcome():
        received = interrupted()
        if received:
            emit(f'INTERRUPTED: {label}; signal {received}. No pass recorded.')
            return 128 + received
        return None

    def abort_outcome():
        if (cancelled := interruption_outcome()) is not None:
            return cancelled
        if time.monotonic() >= deadline:
            emit(f'TIMEOUT: {label}; command deadline exceeded. No pass recorded.')
            return 124
        return None

    started = last_progress = time.monotonic()
    deadline = started + timeout
    emit(f'START: {label}; command deadline {timeout}s')
    try:
        while True:
            outcome = abort_outcome()
            if outcome is not None:
                break
            if selector.select(timeout=.1):
                drain()
            exited = group.exited()
            if exited:
                fully_drained = drain()
                # Check a final line without splitting the stream used for redaction.
                if fully_drained and pending and not discarding and not decoder.getstate()[0]:
                    record_test_pass(redact(pending.rstrip(), password))
            # Draining output may run an early snapshot before we accept the exit.
            outcome = abort_outcome()
            if outcome is not None or exited:
                break
            now = time.monotonic()
            if now - last_progress >= heartbeat:
                emit(f'RUNNING: {label}; elapsed {int(now - started)}s')
                last_progress = time.monotonic()
            if isolate_discovery_started is not None and isolate_diagnostic is not None:
                now = time.monotonic()
                pending_for = now - isolate_discovery_started
                since_last = (now - last_isolate_diagnostic
                              if last_isolate_diagnostic is not None else None)
                if (deadline - now > isolate_diagnostic_minimum_remaining
                        and pending_for >= isolate_diagnostic_after
                        and (since_last is None or since_last >= isolate_diagnostic_interval)):
                    emit('DIAGNOSTIC: integration isolate discovery remains pending; '
                         f'owned live process count {len(group.members())}.')
                    if (not interrupted()
                            and deadline - time.monotonic() > isolate_diagnostic_minimum_remaining):
                        snapshot()
                        last_isolate_diagnostic = time.monotonic()
    finally:
        try:
            clean = group.stop(emit)
            drain(observe=False)
            if pending and not discarding:
                emit_diagnostic(pending, record_pass=False)
        finally:
            selector.close()
            process.stdout.close()
    if not clean:
        emit(f'FAIL: {label}; owned process cleanup incomplete. No pass recorded.')
        return outcome or 125
    code = process.returncode if outcome is None else outcome
    if code == 0 and require_test_pass and not test_passed:
        emit(f'FAIL: {label}; no completed passing test reported.')
        return 1
    elapsed = int(time.monotonic() - started)
    # Cleanup has its own time allowance, but cancellation can still veto a pass.
    if code == 0 and (cancelled := interruption_outcome()) is not None:
        return cancelled
    emit(f'{"PASS" if code == 0 else "FAIL"}: {label}; exit {code}; elapsed {elapsed}s')
    return code


def wait_for_android(env, interrupted=lambda: 0, emit=print, *, timeout=45):
    """Require consecutive usable transports before starting any app/test.

    Only an explicit ADB transport failure permits one reconnect on this
    isolated hosted runner. Never reconnect or retry once a test has started.
    """
    deadline = time.monotonic() + timeout
    consecutive = transport_failures = 0
    reconnected = False

    def probe(args):
        remaining = deadline - time.monotonic()
        if remaining <= 0 or interrupted():
            return None
        try:
            result = subprocess.run(['adb', '-s', 'emulator-5554', *args], env=env,
                                    capture_output=True, text=True,
                                    timeout=min(ADB_PROBE_TIMEOUT, remaining))
            return result.stdout.strip() if result.returncode == 0 else ''
        except (OSError, subprocess.TimeoutExpired):
            return None

    while time.monotonic() < deadline and not interrupted():
        state = probe(['get-state'])
        if state != 'device':
            consecutive = 0
            transport_failures = transport_failures + 1 if state in ('', 'offline') else 0
            if (transport_failures >= 2 and not reconnected
                    and env.get('GITHUB_ACTIONS') == 'true'
                    and env.get('RUNNER_ENVIRONMENT') == 'github-hosted'):
                reconnected = True
                emit('INFRASTRUCTURE: verified ADB transport unavailable; one scoped reconnect.')
                probe(['reconnect'])
        else:
            transport_failures = 0
            boot = probe(['shell', 'getprop', 'sys.boot_completed'])
            sdk = probe(['shell', 'getprop', 'ro.build.version.sdk'])
            package = probe(['shell', 'cmd', 'package', 'path', 'android'])
            if boot == '1' and sdk == '35' and (package or '').startswith('package:'):
                consecutive += 1
                if consecutive == 3 and not interrupted() and time.monotonic() < deadline:
                    emit('NATIVE: Android API 35 transport, boot and package manager stable (3 samples).')
                    return True
            else:
                consecutive = 0
        time.sleep(min(2, max(0, deadline - time.monotonic())))
    emit('FAIL: Android readiness deadline or interruption; no integration test started.')
    return False


def host_resources(emit):
    # Linux comm is limited to 15 bytes; the emulator's actual VM process is
    # qemu-system-x86, even when no process named emulator exists.
    counts = dict(dart=0, java=0, adb=0, emulator=0, qemu=0)
    for entry in Path('/proc').iterdir():
        if entry.name.isdigit():
            try:
                name = (entry/'comm').read_text().strip()
                identity = process_identity(int(entry.name))
            except (OSError, ProcessLookupError):
                continue
            if identity is None or identity[0] in ('Z', 'X'):
                continue
            for key in counts:
                if name.startswith(key):
                    counts[key] += 1
    emit('NATIVE: process counts (no arguments) ' + json.dumps(counts, sort_keys=True))
    for path, keys in (('/proc/meminfo', ('MemAvailable:', 'SwapFree:')),
                       ('/proc/vmstat', ('oom_kill',)),
                       ('/sys/fs/cgroup/memory.events', ('oom ', 'oom_kill '))):
        try:
            values = [line for line in Path(path).read_text().splitlines()
                      if line.startswith(keys)]
            emit(f'NATIVE: {Path(path).name} counters ' + json.dumps(values))
        except OSError:
            emit(f'NATIVE: {Path(path).name} unavailable.')
    emit('NATIVE: free disk bytes ' + str(shutil.disk_usage('.').free))


def native_diagnostics(env, password, emit=print):
    """Fixed read-only probes only: no environment, command lines or logcat dumps."""
    root = Path(env.get('FLUTTER_ROOT', '/nonexistent'))
    try:
        version = json.loads((root/'bin/cache/flutter.version.json').read_text())
        emit('NATIVE: Flutter ' + str(version.get('frameworkVersion', 'unknown')) + '; Dart ' + str(version.get('dartSdkVersion', 'unknown')))
    except (OSError, ValueError):
        emit('NATIVE: Flutter version metadata unavailable.')
    ready = True
    for args in (['adb', 'version'], ['adb', '-s', 'emulator-5554', 'get-state'],
                 ['adb', '-s', 'emulator-5554', 'shell', 'getprop', 'sys.boot_completed'],
                 ['adb', '-s', 'emulator-5554', 'shell', 'getprop', 'ro.build.version.sdk']):
        try:
            result = subprocess.run(args, env=env, capture_output=True, text=True,
                                    timeout=ADB_PROBE_TIMEOUT)
            if 'get-state' in args:
                ready = ready and result.returncode == 0 and result.stdout.strip() == 'device'
            if 'sys.boot_completed' in args:
                ready = ready and result.returncode == 0 and result.stdout.strip() == '1'
            if 'ro.build.version.sdk' in args:
                ready = ready and result.returncode == 0 and result.stdout.strip() == '35'
            emit('NATIVE: ' + ' '.join(args[1:]) + '; exit ' + str(result.returncode))
            if result.returncode == 0:
                for line in result.stdout.splitlines()[:8]:
                    emit(redact(line, password))
        except (OSError, subprocess.TimeoutExpired):
            ready = False
            emit('NATIVE: bounded adb probe unavailable.')
    host_resources(emit)
    for name in ('tcp', 'tcp6'):
        ports = set()
        for line in Path('/proc/net', name).read_text().splitlines()[1:]:
            fields = line.split()
            if fields[3] == '0A':
                ports.add(int(fields[1].split(':')[1], 16))
        emit(f'NATIVE: listening {name} port count {len(ports)}')
    return ready


def native_isolate_liveness(env, emit=print, *, expected_forward=None, phase=None):
    """Report fixed, bounded states during native startup failures or stalls.

    Outputs from adb are never emitted: they may contain process identifiers or
    transport details. These probes are read-only and cannot affect test outcome.
    """
    probes = (
        ('device_ready', ['adb', '-s', 'emulator-5554', 'get-state'], 'device'),
        ('boot_complete', ['adb', '-s', 'emulator-5554', 'shell', 'getprop',
                           'sys.boot_completed'], '1'),
        ('app_process_alive', ['adb', '-s', 'emulator-5554', 'shell', 'pidof',
                               'com.buildpro.buildpro_mobile'], None),
    )
    result = {'expected_forward_present': None}
    for name, args, expected in probes:
        try:
            probe = subprocess.run(args, env=env, capture_output=True, text=True,
                                   timeout=ADB_PROBE_TIMEOUT)
            value = probe.stdout.strip()
            if name == 'device_ready':
                result[name] = probe.returncode == 0 and value == expected
            elif probe.returncode == 0:
                result[name] = value == expected if expected is not None else bool(value)
            elif (name == 'app_process_alive' and probe.returncode == 1
                  and result['device_ready'] is True and result['boot_complete'] is True
                  and not (probe.stderr or '').strip()):
                # pidof returns 1 without output when the process is absent.
                result[name] = False
            else:
                # A failed shell command cannot establish guest/app state.
                result[name] = None
        except (OSError, subprocess.TimeoutExpired):
            result[name] = None
    if expected_forward is not None:
        host_port, device_port = expected_forward
        expected = ['emulator-5554', f'tcp:{host_port}', f'tcp:{device_port}']
        try:
            forward = subprocess.run(['adb', 'forward', '--list'], env=env,
                                     capture_output=True, text=True, timeout=ADB_PROBE_TIMEOUT)
            if forward.returncode == 0:
                result['expected_forward_present'] = any(
                    line.split() == expected for line in forward.stdout.splitlines()
                )
        except (OSError, subprocess.TimeoutExpired):
            pass
    label = phase or 'isolate liveness'
    emit(f'DIAGNOSTIC: {label} ' + json.dumps(result, sort_keys=True))
    if phase:
        host_resources(emit)
    return result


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


def commands_for_suite(suite, path):
    if suite in ('catalog', 'supplier'):
        feature, test = {
            'catalog': ('Material Catalog', 'material_catalog_e2e_test.dart'),
            'supplier': ('Supplier Catalog', 'supplier_catalog_e2e_test.dart'),
        }[suite]
        command = ['flutter', 'test', f'integration_test/{test}',
                   '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose',
                   f'--dart-define-from-file={path}']
        # Keep DDS enabled: Flutter integration_test needs its VM Service
        # golden-comparator event stream, even when this suite has no golden assertions.
        # Supplier exercises several roles and secure-storage sessions on a cold emulator;
        # give its native build and live HTTPS flow a separate bounded 20-minute budget.
        timeout = 1200 if suite == 'supplier' else 720
        return [(f'real HTTPS {feature} integration', timeout, command)]
    if suite == 'material-requests':
        return [
            ('real HTTPS Material Requests integration', 900,
             ['flutter', 'test', 'integration_test/material_requests_e2e_test.dart',
              '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose',
              f'--dart-define-from-file={path}']),
        ]
    if suite != 'default':
        raise RuntimeError('Unknown native integration suite.')
    return [
        ('secure-storage integration', 720, ['flutter', 'test', 'integration_test/secure_storage_test.dart', '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose']),
        ('real HTTPS authentication integration', 480, ['flutter', 'test', 'integration_test/authentication_e2e_test.dart', '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose', f'--dart-define-from-file={path}']),
        ('real HTTPS Project integration', 720, ['flutter', 'test', 'integration_test/projects_e2e_test.dart', '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose', f'--dart-define-from-file={path}']),
    ]


def fixture_passwords(path, suite):
    if not path.is_file() or any(
        entry.stat().st_uid != os.getuid() or entry.stat().st_mode & 0o077
        for entry in (path, path.parent)
    ):
        raise ValueError('Fixture must be private and owned by the current user.')
    fixture = json.loads(path.read_text())
    if (not isinstance(fixture, dict)
            or fixture.get('BUILDPRO_E2E_DISPOSABLE') != 'buildpro_test_clients18'
            or fixture.get('BUILDPRO_E2E_API') != 'https://10.0.2.2:55518'):
        raise ValueError('Expected the disposable Android HTTPS fixture.')
    prefixes = ['BUILDPRO_E2E']
    if suite == 'supplier':
        prefixes.extend('BUILDPRO_E2E_CATALOG_' + role for role in
                        ('SUPPLIER', 'SUPPLIERTWO', 'PROCUREMENTOFFICER', 'MANAGER'))
        ca = base64.b64decode(fixture['BUILDPRO_E2E_CA_BASE64'], validate=True)
        if not ca.startswith(b'-----BEGIN CERTIFICATE-----'):
            raise ValueError('Expected a disposable fixture CA.')
    emails = set()
    credentials = set()
    for prefix in prefixes:
        email = fixture[prefix + '_EMAIL']
        secret = fixture[prefix + '_PASSWORD']
        if (not isinstance(email, str) or not re.fullmatch(r'[a-z0-9._+-]+@buildpro\.test', email)
                or not isinstance(secret, str) or len(secret) < 32
                or (suite == 'supplier' and not re.fullmatch(r'[A-Za-z0-9_-]{43}', secret))
                or email in emails or secret in credentials):
            raise ValueError('Expected distinct synthetic fixture identities.')
        emails.add(email)
        credentials.add(secret)
    return {key: value for key, value in fixture.items()
            if key.startswith('BUILDPRO_E2E_') and key.endswith('_PASSWORD')
            and isinstance(value, str)}


def main():
    repo = Path(__file__).resolve().parents[2]
    suite = os.environ.get('BUILDPRO_ANDROID_SUITE', 'default')
    try:
        path = Path(os.environ['BUILDPRO_E2E_DEFINES']).resolve()
        commands = commands_for_suite(suite, path)
        passwords = fixture_passwords(path, suite)
    except (KeyError, OSError, RuntimeError, TypeError, ValueError):
        print('FAIL: invalid native suite or disposable fixture configuration.')
        return 2
    received = 0

    def on_signal(number, _frame):
        nonlocal received
        received = number

    for number in (signal.SIGTERM, signal.SIGINT):
        signal.signal(number, on_signal)
    env = build_environment(path)
    if not wait_for_android(env, interrupted=lambda: received):
        native_diagnostics(env, passwords)
        return 128 + received if received else 2
    for label, timeout, command in commands:
        if not native_diagnostics(env, passwords):
            print('FAIL: Android API 35 device is not ready; no native pass recorded.')
            return 2
        code = run_command(command, cwd=repo/'mobile', env=env, password=passwords,
                           label=label, timeout=timeout, interrupted=lambda: received,
                           require_test_pass=True,
                           isolate_diagnostic=lambda emit, expected_forward, phase: native_isolate_liveness(
                               env, emit=emit, expected_forward=expected_forward, phase=phase))
        native_diagnostics(env, passwords)
        if code:
            return code
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
