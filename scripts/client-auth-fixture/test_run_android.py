import base64
from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import signal
import sys
import subprocess
import tempfile
import time
import unittest
from unittest.mock import patch

import stop

from run_android import (
    OwnedProcessGroup,
    commands_for_suite,
    fixture_passwords,
    main,
    native_diagnostics,
    native_isolate_liveness,
    process_identity,
    redact,
    run_command,
)


class NativeRunnerTests(unittest.TestCase):
    password = 'synthetic-private-fixture-' + 'z' * 24

    def run_child(self, code, timeout=3, interrupted=lambda: 0, **options):
        output = io.StringIO()
        result = run_command([sys.executable, '-u', '-c', code], cwd=Path.cwd(),
                             env=os.environ.copy(), password=self.password,
                             label='synthetic test process', timeout=timeout,
                             interrupted=interrupted, heartbeat=.1,
                             emit=lambda line: print(line, file=output), **options)
        return result, output.getvalue()

    def test_redacts_raw_encoded_and_header_credentials(self):
        encoded = base64.b64encode(('BUILDPRO_E2E_PASSWORD=' + self.password).encode()).decode()
        for value in [self.password, encoded, 'x' * 43]:
            self.assertNotIn(value, redact('diagnostic ' + value, self.password))
        self.assertEqual(redact('Authorization: Bearer private', self.password), '[credential-bearing diagnostic line suppressed]')
        self.assertEqual(redact('-DBUILDPRO_E2E_PASSWORD=private', self.password), '[credential-bearing diagnostic line suppressed]')
        for line in (
            '--dart-define=BUILDPRO_E2E_PASSWORD=synthetic-value',
            '--dart-defines=synthetic-encoded-one,synthetic-encoded-two',
            'Set-Cookie: buildpro_session=synthetic-session; Secure; HttpOnly',
        ):
            with self.subTest(line=line.split('=', 1)[0]):
                self.assertEqual(
                    redact(line, self.password),
                    '[credential-bearing diagnostic line suppressed]',
                )

    def test_redacts_flutter_verbose_dart_defines_command(self):
        encoded_password = base64.b64encode(
            ('BUILDPRO_E2E_PASSWORD=' + self.password).encode()
        ).decode()
        encoded_origin = base64.b64encode(
            b'BUILDPRO_E2E_API_ORIGIN=https://10.0.2.2:55518'
        ).decode()
        command = (
            'cmd /c flutter drive --verbose '
            f'--DartDefines={encoded_origin},{encoded_password} '
            '--target=integration_test/material_catalog_e2e_test.dart'
        )

        redacted = redact(command, self.password)

        self.assertEqual(
            redacted,
            '[credential-bearing diagnostic line suppressed]',
        )
        self.assertNotIn(encoded_password, redacted)
        self.assertNotIn(encoded_origin, redacted)
        self.assertNotIn('--DartDefines=', redacted)

    def test_redacts_project_fixture_identity_diagnostics(self):
        self.assertNotIn('engineer-projects@buildpro.test', redact('input engineer-projects@buildpro.test', self.password))

    def test_streamed_progress_is_sanitized_and_nonzero_exit_fails(self):
        code, output = self.run_child(f'print({self.password!r}, flush=True); raise SystemExit(3)')
        self.assertEqual(code, 3)
        self.assertNotIn(self.password, output)
        self.assertIn('[REDACTED]', output)
        self.assertIn('FAIL:', output)
        self.assertNotIn('PASS:', output)

    def test_success_requires_a_completed_zero_exit(self):
        code, output = self.run_child('print("synthetic phase", flush=True)')
        self.assertEqual(code, 0)
        self.assertIn('synthetic phase', output)
        self.assertIn('PASS:', output)

    def test_progress_is_delivered_before_the_child_exits(self):
        with tempfile.TemporaryDirectory() as directory:
            release = Path(directory) / 'release'
            output = []

            def emit(line):
                output.append(line)
                if line == 'phase-ready':
                    release.touch()

            child = f'import pathlib,time; print("phase-ready", flush=True); release=pathlib.Path({str(release)!r})\nwhile not release.exists(): time.sleep(.05)'
            code = run_command([sys.executable, '-u', '-c', child], cwd=Path.cwd(),
                               env=os.environ.copy(), password=self.password,
                               label='streaming fixture', timeout=3, emit=emit)
            self.assertEqual(code, 0)
            self.assertIn('phase-ready', output)

    def test_cleanup_never_signals_a_different_program(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory) / 'buildpro-clients18'
            root.mkdir(mode=0o700)
            (root / 'backend.pid').write_text(str(os.getpid()))
            with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'RUNNER_TEMP': directory}), patch('stop.os.kill') as kill, redirect_stdout(io.StringIO()):
                stop.main()
            kill.assert_not_called()

    def test_command_timeout_terminates_its_process(self):
        with tempfile.TemporaryDirectory() as directory:
            pidfile = Path(directory) / 'pid'
            code, output = self.run_child(f'import os,time; open({str(pidfile)!r}, "w").write(str(os.getpid())); time.sleep(30)', timeout=2)
            self.assertEqual(code, 124)
            self.assertIn('TIMEOUT:', output)
            self.assertNotIn('PASS:', output)
            with self.assertRaises(ProcessLookupError):
                os.kill(int(pidfile.read_text()), 0)

    def test_interruption_never_reports_success_and_stops_the_child(self):
        start = time.monotonic()
        code, output = self.run_child('import time; time.sleep(30)', interrupted=lambda: signal.SIGTERM if time.monotonic()-start > .3 else 0)
        self.assertEqual(code, 128 + signal.SIGTERM)
        self.assertIn('INTERRUPTED:', output)
        self.assertNotIn('PASS:', output)

    def test_parent_exit_cleans_descendant_with_inherited_or_closed_stdout(self):
        for inherit in (True, False):
            with self.subTest(inherited_stdout=inherit), tempfile.TemporaryDirectory() as directory:
                marker = Path(directory)/'child'
                child = f'import os,time; open({str(marker)!r},"w").write(str(os.getpid())); time.sleep(30)'
                parent = ('import subprocess,sys,pathlib,time; '
                          f'subprocess.Popen([sys.executable,"-c",{child!r}]'
                          + ('); ' if inherit else ',stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL); ')
                          + f'marker=pathlib.Path({str(marker)!r})\nwhile not marker.exists(): time.sleep(.01)')
                started = time.monotonic()
                code, output = self.run_child(parent, timeout=2)
                self.assertEqual(code, 0, output)
                self.assertLess(time.monotonic()-started, 2)
                pid = int(marker.read_text())
                item = __import__('run_android').process_identity(pid)
                self.assertTrue(item is None or item[0] == 'Z', 'Owned descendant remained alive.')
                self.assertIn('CLEANUP:', output)
                self.assertIn('PASS:', output)

    def test_graceful_cleanup_escalates_only_when_needed(self):
        for ignore in (False, True):
            with self.subTest(ignore_term=ignore), tempfile.TemporaryDirectory() as directory:
                marker = Path(directory)/'ready'
                handler = 'signal.SIG_IGN' if ignore else 'lambda *args: sys.exit(0)'
                child = (f'import signal,sys,time,pathlib; signal.signal(signal.SIGTERM,{handler}); '
                         f'pathlib.Path({str(marker)!r}).touch(); time.sleep(30)')
                parent = ('import subprocess,sys,pathlib,time; '
                          f'subprocess.Popen([sys.executable,"-c",{child!r}]); marker=pathlib.Path({str(marker)!r})'
                          '\nwhile not marker.exists(): time.sleep(.01)')
                with patch('run_android.os.killpg', wraps=os.killpg) as kill:
                    code, output = self.run_child(parent)
                self.assertEqual(code, 0, output)
                signals = [call.args[1] for call in kill.call_args_list]
                self.assertIn(signal.SIGTERM, signals)
                self.assertEqual(signal.SIGKILL in signals, ignore)

    def test_cleanup_preserves_an_unrelated_process_group(self):
        other = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(30)'], start_new_session=True)
        try:
            code, _ = self.run_child('print("done")')
            self.assertEqual(code, 0)
            self.assertIsNone(other.poll())
        finally:
            other.terminate()
            other.wait(timeout=3)

    def test_already_exited_group_never_receives_a_signal(self):
        child = subprocess.Popen([sys.executable, '-c', 'pass'], start_new_session=True)
        group = OwnedProcessGroup(child)
        child.wait(timeout=3)
        with patch('run_android.os.killpg') as kill:
            self.assertTrue(group.stop(lambda line: None))
        kill.assert_not_called()

    def test_anchor_identity_mismatch_refuses_signal(self):
        child = subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(30)'], start_new_session=True)
        group = OwnedProcessGroup(child)
        try:
            group.identity = (*group.identity[:3], -1)
            with patch('run_android.os.killpg') as kill, self.assertRaises(RuntimeError):
                group.signal(signal.SIGTERM)
            kill.assert_not_called()
        finally:
            child.terminate()
            child.wait(timeout=3)

    def test_sigint_preserves_interruption_exit_and_never_passes(self):
        start = time.monotonic()
        code, output = self.run_child('import time; time.sleep(30)', interrupted=lambda: signal.SIGINT if time.monotonic()-start > .2 else 0)
        self.assertEqual(code, 128 + signal.SIGINT)
        self.assertNotIn('PASS:', output)

    def test_incomplete_cleanup_never_reports_pass(self):
        with patch('run_android.OwnedProcessGroup.stop', autospec=True) as stop_group:
            def incomplete(group, emit):
                group.process.wait(timeout=3)
                return False
            stop_group.side_effect = incomplete
            code, output = self.run_child('pass')
        self.assertEqual(code, 125)
        self.assertNotIn('PASS:', output)

    def test_verbose_diagnostics_hide_defines_identities_and_vm_auth_paths(self):
        for line in ('executing flutter --dart-define=secret', 'dart-defines=encoded',
                     'BUILDPRO_E2E_PASSWORD=' + self.password,
                     'VM service http://127.0.0.1:1234/private-vm-key=/ws',
                     'engineer-projects@buildpro.test'):
            clean = redact(line, self.password)
            self.assertNotIn(self.password, clean)
            self.assertNotIn('private-vm-key', clean)
            self.assertNotIn('engineer-projects@buildpro.test', clean)
            self.assertNotIn('encoded', clean)

    def test_diagnostics_use_only_bounded_read_only_adb_probes(self):
        output = []
        with patch('run_android.subprocess.run') as run:
            run.return_value = subprocess.CompletedProcess([], 0, 'device\n')
            native_diagnostics({}, self.password, emit=output.append)
        for call in run.call_args_list:
            self.assertLessEqual(call.kwargs['timeout'], 5)
            self.assertEqual(call.args[0][0], 'adb')
            self.assertFalse(any(word in call.args[0] for word in ('kill-server', 'logcat', 'emu')))
        self.assertTrue(any('process counts' in line for line in output))

    def test_isolate_liveness_uses_fixed_bounded_probes_without_output_values(self):
        output = []

        def probe(args, **kwargs):
            if 'get-state' in args:
                value = 'device\n'
            elif 'sys.boot_completed' in args:
                value = '1\n'
            else:
                value = '9876\n'
            return subprocess.CompletedProcess(args, 0, value)

        with patch('run_android.subprocess.run', side_effect=probe) as run:
            result = native_isolate_liveness({}, emit=output.append)

        self.assertEqual(
            result,
            {
                'app_process_alive': True,
                'boot_complete': True,
                'device_ready': True,
            },
        )
        self.assertNotIn('9876', '\n'.join(output))
        for call in run.call_args_list:
            self.assertEqual(call.kwargs['timeout'], 2)
            self.assertEqual(call.args[0][0], 'adb')
            self.assertFalse(
                any(word in call.args[0] for word in ('kill-server', 'logcat', 'emu')),
            )

    def test_isolate_liveness_reports_unavailable_probe_without_raw_error(self):
        output = []

        with patch(
            'run_android.subprocess.run',
            side_effect=subprocess.TimeoutExpired(['adb'], 2, output='synthetic-secret'),
        ):
            result = native_isolate_liveness({}, emit=output.append)

        self.assertEqual(
            result,
            {
                'app_process_alive': None,
                'boot_complete': None,
                'device_ready': None,
            },
        )
        self.assertNotIn('synthetic-secret', '\n'.join(output))

    def test_stalled_isolate_emits_diagnostics_without_changing_timeout_failure(self):
        output = []
        diagnostics = []
        child = (
            'import time; '
            'print("Finding the correct isolate with the integration test service extension", '
            'flush=True); time.sleep(30)'
        )

        def record_diagnostic(emit):
            diagnostics.append('called')
            emit('DIAGNOSTIC: synthetic safe snapshot')

        code = run_command(
            [sys.executable, '-u', '-c', child],
            cwd=Path.cwd(),
            env=os.environ.copy(),
            password=self.password,
            label='synthetic isolate stall',
            timeout=.5,
            heartbeat=.05,
            isolate_diagnostic=record_diagnostic,
            isolate_diagnostic_after=.1,
            isolate_diagnostic_interval=.1,
            isolate_diagnostic_minimum_remaining=.1,
            emit=output.append,
        )

        self.assertEqual(code, 124)
        self.assertGreaterEqual(len(diagnostics), 1)
        self.assertTrue(any('isolate discovery remains pending' in line for line in output))
        self.assertIn('FAIL: synthetic isolate stall; exit 124', '\n'.join(output))
        self.assertFalse(any(line.startswith('PASS:') for line in output))


    def test_native_preflight_rejects_offline_or_unbooted_or_wrong_sdk(self):
        for failure in ('get-state', 'sys.boot_completed', 'ro.build.version.sdk', None):
            def probe(args, **kwargs):
                if 'get-state' in args:
                    value = 'offline' if failure == 'get-state' else 'device'
                elif 'sys.boot_completed' in args:
                    value = '0' if failure == 'sys.boot_completed' else '1'
                elif 'ro.build.version.sdk' in args:
                    value = '34' if failure == 'ro.build.version.sdk' else '35'
                else:
                    value = 'bounded version/port diagnostic'
                return subprocess.CompletedProcess(args, 0, value)
            with self.subTest(failure=failure), patch('run_android.subprocess.run', side_effect=probe):
                self.assertEqual(native_diagnostics({}, self.password, emit=lambda line: None), failure is None)

    def test_catalog_suite_is_explicit_and_cannot_silently_skip_its_test(self):
        commands = commands_for_suite('catalog', '/private/defines.json')
        self.assertEqual(len(commands), 1)
        self.assertEqual(commands[0][0], 'real HTTPS Material Catalog integration')
        self.assertIn('integration_test/material_catalog_e2e_test.dart', commands[0][2])
        self.assertIn('--dart-define-from-file=/private/defines.json', commands[0][2])
        with self.assertRaisesRegex(RuntimeError, 'Unknown native integration suite'):
            commands_for_suite('typo', '/private/defines.json')

    def test_material_request_suite_is_explicit_and_runs_only_its_test(self):
        commands = commands_for_suite('material-requests', '/private/defines.json')
        self.assertEqual(len(commands), 1)
        label, timeout, command = commands[0]
        self.assertEqual(label, 'real HTTPS Material Requests integration')
        self.assertGreater(timeout, 0)
        self.assertIn('integration_test/material_requests_e2e_test.dart', command)
        self.assertIn('--dart-define-from-file=/private/defines.json', command)
        self.assertEqual(command[command.index('-d') + 1], 'emulator-5554')
        self.assertFalse(any('material_catalog' in part for part in command))

    def test_supplier_suite_disables_dds_for_one_native_command(self):
        path = '/private/defines.json'
        self.assertEqual(commands_for_suite('supplier', path), [
            ('real HTTPS Supplier Catalog integration', 720,
             ['flutter', 'test', 'integration_test/supplier_catalog_e2e_test.dart',
              '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose',
              f'--dart-define-from-file={path}', '--no-dds']),
        ])

    def test_other_native_suites_keep_default_dds(self):
        for suite in ('catalog', 'material-requests', 'default'):
            with self.subTest(suite=suite):
                for _, _, command in commands_for_suite(suite, '/private/defines.json'):
                    self.assertNotIn('--no-dds', command)

    def supplier_fixture(self, directory):
        defines = {
            'BUILDPRO_E2E_API': 'https://10.0.2.2:55518',
            'BUILDPRO_E2E_DISPOSABLE': 'buildpro_test_clients18',
            'BUILDPRO_E2E_CA_BASE64': base64.b64encode(
                b'-----BEGIN CERTIFICATE-----\nfixture-parser-test\n-----END CERTIFICATE-----\n'
            ).decode(),
        }
        for index, suffix in enumerate(('', '_CATALOG_SUPPLIER', '_CATALOG_SUPPLIERTWO',
                                        '_CATALOG_PROCUREMENTOFFICER', '_CATALOG_MANAGER')):
            defines[f'BUILDPRO_E2E{suffix}_EMAIL'] = f'fixture{index}@buildpro.test'
            defines[f'BUILDPRO_E2E{suffix}_PASSWORD'] = chr(65 + index) * 43
        path = Path(directory) / 'defines.json'
        path.write_text(json.dumps(defines))
        path.chmod(0o600)
        return path, defines

    def test_supplier_suite_requires_exactly_one_expanded_passing_result(self):
        for result, status in (('', 1), ('00:00 +0 ~1: All tests skipped!', 1),
                               ('00:42 +1: All tests passed!', 0)):
            with self.subTest(result=result):
                code, output = self.run_child(f'print({result!r})', require_test_pass=True)
                self.assertEqual(code, status)
                self.assertEqual('PASS:' in output, status == 0)
        code, output = self.run_child(
            "print('00:42 +1: All tests passed!'); raise SystemExit(17)",
            require_test_pass=True,
        )
        self.assertEqual(code, 17)
        self.assertNotIn('PASS:', output)

    def test_supplier_timeout_cleans_process_and_records_no_pass(self):
        with tempfile.TemporaryDirectory() as directory:
            marker = Path(directory) / 'pid'
            child = f'import os,pathlib,time; pathlib.Path({str(marker)!r}).write_text(str(os.getpid())); time.sleep(30)'
            code, output = self.run_child(child, timeout=1, require_test_pass=True)
            self.assertEqual(code, 124)
            process = process_identity(int(marker.read_text()))
            self.assertTrue(process is None or process[0] == 'Z')
            self.assertNotIn('PASS:', output)

    def test_supplier_runner_prefers_missing_device_failure_and_propagates_exit(self):
        for ready, expected in ((False, 2), (True, 17)):
            with self.subTest(ready=ready), tempfile.TemporaryDirectory() as directory:
                path, _ = self.supplier_fixture(directory)
                output = io.StringIO()
                with patch.dict(os.environ, BUILDPRO_ANDROID_SUITE='supplier',
                                BUILDPRO_E2E_DEFINES=str(path)), redirect_stdout(output), \
                     patch('run_android.native_diagnostics', return_value=ready), \
                     patch('run_android.signal.signal'), \
                     patch('run_android.run_command', return_value=17) as run:
                    self.assertEqual(main(), expected)
                if ready:
                    run.assert_called_once()
                    self.assertIn('integration_test/supplier_catalog_e2e_test.dart', run.call_args.args[0])
                    self.assertIn('emulator-5554', run.call_args.args[0])
                    self.assertIn(f'--dart-define-from-file={path}', run.call_args.args[0])
                    self.assertTrue(run.call_args.kwargs['require_test_pass'])
                else:
                    run.assert_not_called()
                    self.assertIn('Android API 35 device is not ready', output.getvalue())
                self.assertNotIn('PASS:', output.getvalue())

    def test_supplier_fixture_rejects_insecure_inputs_without_echoing_them(self):
        with tempfile.TemporaryDirectory() as directory:
            path, fixture = self.supplier_fixture(directory)
            self.assertEqual(len(fixture_passwords(path, 'supplier')), 5)
            mutations = (
                {'BUILDPRO_E2E_API': 'http://10.0.2.2:55518'},
                {'BUILDPRO_E2E_DISPOSABLE': 'buildpro_dev'},
                {'BUILDPRO_E2E_CA_BASE64': 'not-a-ca'},
                {'BUILDPRO_E2E_CATALOG_SUPPLIER_EMAIL': 'private@example.com'},
                {'BUILDPRO_E2E_CATALOG_SUPPLIERTWO_EMAIL': fixture['BUILDPRO_E2E_CATALOG_SUPPLIER_EMAIL']},
                {'BUILDPRO_E2E_CATALOG_MANAGER_PASSWORD': 'short'},
                {'BUILDPRO_E2E_CATALOG_PROCUREMENTOFFICER_PASSWORD': fixture['BUILDPRO_E2E_CATALOG_MANAGER_PASSWORD']},
            )
            for mutation in mutations:
                with self.subTest(field=next(iter(mutation))):
                    path.write_text(json.dumps(fixture | mutation))
                    with self.assertRaises(ValueError):
                        fixture_passwords(path, 'supplier')

            del fixture['BUILDPRO_E2E_CATALOG_SUPPLIERTWO_EMAIL']
            path.write_text(json.dumps(fixture))
            output = io.StringIO()
            with patch.dict(os.environ, BUILDPRO_ANDROID_SUITE='supplier',
                            BUILDPRO_E2E_DEFINES=str(path)), redirect_stdout(output), \
                 patch('run_android.native_diagnostics') as probe:
                self.assertEqual(main(), 2)
            probe.assert_not_called()
            self.assertEqual(output.getvalue().strip(), 'FAIL: invalid native suite or disposable fixture configuration.')
            path.chmod(0o644)
            with self.assertRaisesRegex(ValueError, 'must be private'):
                fixture_passwords(path, 'supplier')

    def test_supplier_passwords_and_dart_defines_are_redacted_from_stream(self):
        with tempfile.TemporaryDirectory() as directory:
            path, _ = self.supplier_fixture(directory)
            passwords = fixture_passwords(path, 'supplier')
            values = [
                value for key, secret in passwords.items()
                for value in (secret, base64.b64encode(f'{key}={secret}'.encode()).decode())
            ]
            line = ' '.join(values)
            output = io.StringIO()
            script = f'print({line!r}); print("--DartDefines=value"); print("--dart-define-from-file={path}")'
            code = run_command([sys.executable, '-c', script], cwd=Path.cwd(),
                               env=os.environ, password=passwords, label='supplier diagnostics',
                               timeout=3, emit=lambda message: print(message, file=output))
            self.assertEqual(code, 0)
            for value in [*values, str(path), '--DartDefines=']:
                self.assertNotIn(value, output.getvalue())


if __name__ == '__main__':
    unittest.main()
