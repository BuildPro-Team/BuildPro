import base64
from contextlib import redirect_stdout
import inspect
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
    wait_for_android,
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

    def test_sigterm_during_cleanup_prevents_pass_and_preserves_nonzero_exit(self):
        stop = OwnedProcessGroup.stop
        for child_exit, expected in ((0, 128 + signal.SIGTERM), (17, 17)):
            with self.subTest(child_exit=child_exit):
                received = 0

                def interrupt_cleanup(group, emit):
                    nonlocal received
                    received = signal.SIGTERM
                    return stop(group, emit)

                with patch('run_android.OwnedProcessGroup.stop', autospec=True,
                           side_effect=interrupt_cleanup):
                    code, output = self.run_child(
                        f'print("00:42 +1: All tests passed!"); raise SystemExit({child_exit})',
                        interrupted=lambda: received, require_test_pass=True,
                    )
                self.assertEqual(code, expected, output)
                self.assertNotIn('PASS:', output)
                if child_exit == 0:
                    self.assertIn('INTERRUPTED:', output)

    def test_cleanup_allowance_can_outlast_command_deadline(self):
        stop = OwnedProcessGroup.stop
        now = 0

        def finish_cleanup(group, emit):
            nonlocal now
            clean = stop(group, emit)
            now = 4
            return clean

        with (
            patch('run_android.time.monotonic', side_effect=lambda: now),
            patch('run_android.OwnedProcessGroup.stop', autospec=True, side_effect=finish_cleanup),
        ):
            code, output = self.run_child('print("00:42 +1: All tests passed!")', timeout=3,
                                          require_test_pass=True)
        self.assertEqual(code, 0, output)
        self.assertIn('PASS: synthetic test process; exit 0; elapsed 4s', output)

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
            self.assertLessEqual(call.kwargs['timeout'], 2)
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
                'expected_forward_present': None,
            },
        )
        self.assertEqual(run.call_count, 3)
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
                'expected_forward_present': None,
            },
        )
        self.assertNotIn('synthetic-secret', '\n'.join(output))

    def test_transport_loss_does_not_claim_the_guest_or_app_crashed(self):
        failure = subprocess.CompletedProcess([], 1, '', 'device not found')
        with patch('run_android.subprocess.run', return_value=failure):
            result = native_isolate_liveness({}, emit=lambda line: None)
        self.assertIs(result['device_ready'], False)
        self.assertIsNone(result['boot_complete'])
        self.assertIsNone(result['app_process_alive'])

    def test_online_booted_guest_can_report_absent_app(self):
        replies = [subprocess.CompletedProcess([], 0, 'device'),
                   subprocess.CompletedProcess([], 0, '1'),
                   subprocess.CompletedProcess([], 1, '', '')]
        with patch('run_android.subprocess.run', side_effect=replies):
            result = native_isolate_liveness({}, emit=lambda line: None)
        self.assertIs(result['device_ready'], True)
        self.assertIs(result['boot_complete'], True)
        self.assertIs(result['app_process_alive'], False)

    def test_forward_probe_requires_exact_serial_and_both_ports(self):
        unrelated = (
            'other-emulator tcp:35241 tcp:43872\n'
            'emulator-5554 tcp:35241 tcp:43873\n'
            'emulator-5554 tcp:35242 tcp:43872\n'
        )
        for match in (True, False):
            with self.subTest(match=match):
                output = []
                listing = unrelated + ('emulator-5554  tcp:35241 tcp:43872\n' if match else '')

                def probe(args, **kwargs):
                    if args == ['adb', 'forward', '--list']:
                        return subprocess.CompletedProcess(args, 0, listing, 'raw ADB error')
                    return subprocess.CompletedProcess(args, 0, '98765\n', 'raw ADB error')

                with patch('run_android.subprocess.run', side_effect=probe) as run:
                    result = native_isolate_liveness(
                        {}, emit=output.append, expected_forward=(35241, 43872),
                        phase='isolate-discovery-failure',
                    )

                self.assertIs(result['expected_forward_present'], match)
                self.assertEqual(run.call_count, 4)
                self.assertEqual(run.call_args.args[0], ['adb', 'forward', '--list'])
                self.assertTrue(all(call.kwargs['timeout'] <= 2 for call in run.call_args_list))
                prefix = 'DIAGNOSTIC: isolate-discovery-failure '
                self.assertTrue(output[0].startswith(prefix))
                self.assertEqual(json.loads(output[0][len(prefix):]), result)
                for private in ('35241', '43872', 'other-emulator', '98765', 'raw ADB error'):
                    self.assertNotIn(private, output[0])

    def test_unavailable_forward_probe_reports_null(self):
        for failure in (
            subprocess.CompletedProcess([], 1, 'raw forward listing', 'raw ADB error'),
            subprocess.TimeoutExpired(['adb', 'forward', '--list'], 2, output='raw forward listing'),
            OSError('raw ADB error'),
        ):
            with self.subTest(failure=type(failure).__name__):
                output = []
                probe = subprocess.CompletedProcess([], 0, 'device\n')
                with patch('run_android.subprocess.run', side_effect=[probe] * 3 + [failure]):
                    result = native_isolate_liveness({}, emit=output.append, expected_forward=(35241, 43872))
                self.assertIsNone(result['expected_forward_present'])
                self.assertNotIn('raw ', '\n'.join(output))

    def test_dds_failure_takes_one_snapshot_before_runner_cleanup(self):
        snapshots = []
        events = []
        original_stop = OwnedProcessGroup.stop

        def stop_group(group, emit):
            events.append('cleanup')
            return original_stop(group, emit)

        def snapshot(emit, expected_forward, phase):
            snapshots.append((expected_forward, phase))
            events.append(phase)
            emit(f'DIAGNOSTIC: {phase}')

        child = (
            'print("[ +5 ms] executing: adb forward tcp:0 tcp:43872"); '
            'print("[ +5 ms] 35241"); '
            'print("Forwarded host port 35241 to device port 43872 for VM Service"); '
            'print("Warning: Failed to start DDS: Failed to start Dart Development Service"); '
            'print("Failed to start DDS"); raise SystemExit(7)'
        )
        with patch.object(OwnedProcessGroup, 'stop', stop_group):
            code, output = self.run_child(child, timeout=15, isolate_diagnostic=snapshot)

        self.assertEqual(snapshots, [((35241, 43872), 'dds-start-failure')])
        self.assertEqual(events, ['dds-start-failure', 'cleanup'])
        self.assertEqual(code, 7)
        self.assertEqual(output.count('DIAGNOSTIC: dds-start-failure'), 1)
        self.assertNotIn('35241', output)
        self.assertNotIn('43872', output)

    def test_isolate_failure_takes_one_snapshot_with_split_stdout_markers(self):
        snapshots = []

        def snapshot(emit, expected_forward, phase):
            snapshots.append((expected_forward, phase))
            emit(f'DIAGNOSTIC: {phase}')

        # Force every lifecycle marker to span multiple reads of the child pipe.
        read = os.read

        def read_small_chunks(fd, size):
            return read(fd, 8 if size == 4096 else size)

        child = (
            'print("Forwarded host port 35241 to device port 43872 for VM Service"); '
            'print("Finding the correct isolate with the integration test service extension"); '
            'print("VmServiceDisappearedException"); '
            'print("VmServiceDisappearedException"); raise SystemExit(1)'
        )
        with patch('run_android.os.read', side_effect=read_small_chunks):
            code, output = self.run_child(child, timeout=15, isolate_diagnostic=snapshot,
                                          require_test_pass=True)

        self.assertEqual(snapshots, [((35241, 43872), 'isolate-discovery-failure')])
        self.assertEqual(output.count('DIAGNOSTIC: isolate-discovery-failure'), 1)
        self.assertEqual(code, 1)
        self.assertNotIn('PASS:', output)

    def test_startup_and_out_of_phase_vm_error_do_not_take_early_snapshots(self):
        child = (
            'print("VmServiceDisappearedException"); '
            'print("Starting Dart Development Service"); '
            'print("Finding the correct isolate with the integration test service extension"); '
            'print("connected to test device, now awaiting test result"); '
            'print("VmServiceDisappearedException"); '
            'print("00:00 +1: All tests passed!")'
        )
        with patch('run_android.native_isolate_liveness') as snapshot:
            code, output = self.run_child(child, timeout=15, isolate_diagnostic=snapshot,
                                          require_test_pass=True)
        snapshot.assert_not_called()
        self.assertEqual(code, 0)
        self.assertIn('PASS:', output)

    def test_early_snapshot_is_skipped_without_ten_second_reserve(self):
        for progress in (
            ('Failed to start DDS',),
            ('Finding the correct isolate with the integration test service extension',
             'VmServiceDisappearedException'),
        ):
            with self.subTest(marker=progress[-1]):
                trace = '\n'.join(progress)
                child = f'print({trace!r}); raise SystemExit(9)'
                with patch('run_android.native_isolate_liveness') as snapshot:
                    code, output = self.run_child(child, timeout=10, isolate_diagnostic=snapshot)
                snapshot.assert_not_called()
                self.assertEqual(code, 9)
                self.assertNotIn('DIAGNOSTIC:', output)

    def test_snapshot_exception_preserves_exit_and_cannot_report_pass(self):
        child = 'print("Failed to start DDS"); print("00:00 +1: All tests passed!"); raise SystemExit(6)'
        with patch('run_android.native_isolate_liveness', side_effect=OSError('raw ADB error')) as snapshot:
            code, output = self.run_child(child, timeout=15, isolate_diagnostic=snapshot,
                                          require_test_pass=True)
        snapshot.assert_called_once()
        self.assertEqual(code, 6)
        self.assertIn('DIAGNOSTIC: dds-start-failure: bounded ADB probes unavailable.', output)
        self.assertIn('FAIL: synthetic test process; exit 6', output)
        self.assertNotIn('raw ADB error', output)
        self.assertNotIn('PASS:', output)

    def test_periodic_diagnostic_keeps_30_second_delay_60_second_interval_and_reserve(self):
        parameters = inspect.signature(run_command).parameters
        self.assertEqual(parameters['isolate_diagnostic_after'].default, 30)
        self.assertEqual(parameters['isolate_diagnostic_interval'].default, 60)
        self.assertEqual(parameters['isolate_diagnostic_minimum_remaining'].default, 10)

    def run_overlapping_diagnostics(self, timeout, *, interrupted_by=0, exit_drain_time=None,
                                    periodic_notice_time=0):
        now = 0
        snapshots = []
        output = []
        pass_marker = '00:00 +1: All tests passed!'
        readiness = iter(((1, True), (30, False), (31, True)))
        chunks = iter((
            b'Forwarded host port 12345 to device port 23456 for VM Service\n'
            b'Finding the correct isolate with the integration test service extension\n',
            None,
            b'VmServiceDisappearedException\n',
            None,
            (pass_marker + '\n').encode() if exit_drain_time is not None else b'',
        ))

        def select_output(**_):
            nonlocal now
            next_time, ready = next(readiness, (timeout, False))
            now = max(now, next_time)
            return ready

        def read_output(*_):
            chunk = next(chunks, b'')
            if chunk is None:
                raise BlockingIOError
            return chunk

        def snapshot(_emit, _expected_forward, phase):
            nonlocal now
            snapshots.append((phase, now))
            now += 8  # Four bounded probes can each consume two seconds.

        def emit(line):
            nonlocal now
            output.append(line)
            if line == pass_marker and exit_drain_time is not None:
                now += exit_drain_time
            if line.startswith('DIAGNOSTIC: integration isolate discovery remains pending;'):
                now += periodic_notice_time

        with (
            patch('run_android.subprocess.Popen') as popen,
            patch('run_android.OwnedProcessGroup') as owned_group,
            patch('run_android.os.set_blocking'),
            patch('run_android.os.read', side_effect=read_output),
            patch('run_android.selectors.DefaultSelector') as selector,
            patch('run_android.time.monotonic', side_effect=lambda: now),
        ):
            popen.return_value.returncode = 0
            group = owned_group.return_value
            group.exited.side_effect = lambda: exit_drain_time is not None and bool(snapshots)
            group.stop.return_value = True
            selector.return_value.select.side_effect = select_output
            code = run_command(
                ['synthetic-command'], cwd=Path.cwd(), env={}, password=self.password,
                label='synthetic isolate overlap', timeout=timeout, emit=emit,
                interrupted=lambda: interrupted_by if snapshots else 0,
                isolate_diagnostic=snapshot, require_test_pass=True,
            )
            group.stop.assert_called_once()
        return code, snapshots, '\n'.join(output)

    def test_periodic_snapshot_checks_reserve_after_overlapping_early_snapshot(self):
        for remaining, notice_time, takes_periodic in ((4, 0, False), (10, 0, False),
                                                        (11, 0, True), (11, 1, False)):
            with self.subTest(remaining=remaining, notice_time=notice_time):
                deadline = 39 + remaining
                code, snapshots, output = self.run_overlapping_diagnostics(
                    deadline, periodic_notice_time=notice_time,
                )
                expected = [('isolate-discovery-failure', 31)]
                if takes_periodic:
                    expected.append((None, 39))
                self.assertEqual(snapshots, expected)
                self.assertEqual(code, 124)
                self.assertIn(f'exit 124; elapsed {deadline}s', output)
                self.assertNotIn('PASS:', output)

    def test_interruption_during_early_snapshot_prevents_periodic_snapshot_and_pass(self):
        for exit_drain_time in (None, 0):
            with self.subTest(child_exited=exit_drain_time is not None):
                code, snapshots, output = self.run_overlapping_diagnostics(
                    60, interrupted_by=signal.SIGTERM, exit_drain_time=exit_drain_time,
                )
                self.assertEqual(code, 128 + signal.SIGTERM)
                self.assertEqual(snapshots, [('isolate-discovery-failure', 31)])
                self.assertIn('INTERRUPTED:', output)
                self.assertNotIn('PASS:', output)

    def test_deadline_during_exit_drain_takes_precedence_over_passing_output(self):
        code, snapshots, output = self.run_overlapping_diagnostics(43, exit_drain_time=4)
        self.assertEqual(code, 124)
        self.assertEqual(snapshots, [('isolate-discovery-failure', 31)])
        self.assertIn('00:00 +1: All tests passed!', output)
        self.assertIn('TIMEOUT:', output)
        self.assertNotIn('PASS:', output)

    def test_stalled_isolate_emits_diagnostics_without_changing_timeout_failure(self):
        output = []
        diagnostics = []
        child = (
            'import time; '
            'print("Finding the correct isolate with the integration test service extension", '
            'flush=True); time.sleep(30)'
        )

        def record_diagnostic(emit, expected_forward, phase):
            diagnostics.append((expected_forward, phase))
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
        self.assertGreaterEqual(len(diagnostics), 2)
        self.assertTrue(all(state == (None, None) for state in diagnostics))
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

    def test_readiness_requires_three_consecutive_package_manager_samples(self):
        states = iter(['device', 'device', 'offline', 'device', 'device', 'device'])

        def probe(args, **kwargs):
            if 'get-state' in args:
                value = next(states)
            elif 'sys.boot_completed' in args:
                value = '1'
            elif 'ro.build.version.sdk' in args:
                value = '35'
            else:
                value = 'package:/system/framework/framework-res.apk'
            return subprocess.CompletedProcess(args, 0, value)

        with patch('run_android.subprocess.run', side_effect=probe) as run, \
             patch('run_android.time.sleep'):
            self.assertTrue(wait_for_android({}, emit=lambda line: None))
        self.assertEqual(sum('get-state' in call.args[0] for call in run.call_args_list), 6)
        self.assertFalse(any('reconnect' in call.args[0] for call in run.call_args_list))

    def test_readiness_reconnects_only_once_for_explicit_transport_failure(self):
        states = iter(['offline', 'offline', 'offline', 'offline', 'device', 'device', 'device'])

        def probe(args, **kwargs):
            if 'get-state' in args:
                value = next(states)
            elif 'sys.boot_completed' in args:
                value = '1'
            elif 'ro.build.version.sdk' in args:
                value = '35'
            else:
                value = 'package:/system/framework/framework-res.apk'
            return subprocess.CompletedProcess(args, 0, value)

        with patch('run_android.subprocess.run', side_effect=probe) as run, \
             patch('run_android.time.sleep'):
            self.assertTrue(wait_for_android({'GITHUB_ACTIONS': 'true',
                                              'RUNNER_ENVIRONMENT': 'github-hosted'},
                                             emit=lambda line: None))
        self.assertEqual(sum('reconnect' in call.args[0] for call in run.call_args_list), 1)
        self.assertTrue(all(call.args[0][:3] == ['adb', '-s', 'emulator-5554']
                            for call in run.call_args_list))

    def test_readiness_interruption_starts_no_probe_or_reconnect(self):
        with patch('run_android.subprocess.run') as run:
            self.assertFalse(wait_for_android({}, interrupted=lambda: signal.SIGTERM,
                                              emit=lambda line: None))
        run.assert_not_called()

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

    def test_supplier_suite_has_extended_deadline_and_keeps_dds_enabled(self):
        path = '/private/defines.json'
        self.assertEqual(commands_for_suite('supplier', path), [
            ('real HTTPS Supplier Catalog integration', 1200,
             ['flutter', 'test', 'integration_test/supplier_catalog_e2e_test.dart',
              '-d', 'emulator-5554', '--reporter', 'expanded', '--verbose',
              f'--dart-define-from-file={path}']),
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
        for result, status in (('', 1), ('00:00 +0 ~1: All tests skipped!\n', 1),
                               ('00:42 +1: All tests passed!\n', 0),
                               ('00:42 +1: All tests passed!', 0)):
            with self.subTest(result=result):
                code, output = self.run_child(f'import sys; sys.stdout.write({result!r})',
                                              require_test_pass=True)
                self.assertEqual(code, status)
                self.assertEqual('PASS:' in output, status == 0)
        code, output = self.run_child(
            "print('00:42 +1: All tests passed!'); raise SystemExit(17)",
            require_test_pass=True,
        )
        self.assertEqual(code, 17)
        self.assertNotIn('PASS:', output)

    def test_supplier_acceptance_uses_only_precleanup_output(self):
        marker = '00:42 +1: All tests passed!'
        cases = (
            ('cleanup marker with newline', '', marker + '\n', 1),
            ('cleanup marker without newline', '', marker, 1),
            ('marker completed during cleanup', '00:42 +1: ', 'All tests passed!\n', 1),
            ('complete marker before cleanup', marker, ' followed by cleanup output\n', 0),
            ('credential split across cleanup', self.password[:20], self.password[20:] + '\n', 1),
        )
        for case, before_cleanup, during_cleanup, expected in cases:
            with self.subTest(case=case), tempfile.TemporaryDirectory() as directory:
                ready = str(Path(directory) / 'ready')
                descendant = (
                    'import pathlib,signal,sys,time\n'
                    'def on_term(*_):\n'
                    f'    sys.stdout.write({during_cleanup!r})\n'
                    '    sys.stdout.flush()\n'
                    '    raise SystemExit(0)\n'
                    'signal.signal(signal.SIGTERM, on_term)\n'
                    f'pathlib.Path({ready!r}).touch()\n'
                    'time.sleep(30)\n'
                )
                parent = (
                    'import pathlib,subprocess,sys,time\n'
                    f'subprocess.Popen([sys.executable, "-u", "-c", {descendant!r}])\n'
                    f'while not pathlib.Path({ready!r}).exists(): time.sleep(.01)\n'
                    f'sys.stdout.write({before_cleanup!r})\n'
                )
                code, output = self.run_child(parent, require_test_pass=True)
                self.assertIn('sending TERM', output)
                self.assertEqual(code, expected, output)
                self.assertEqual('PASS:' in output, expected == 0)
                if case == 'credential split across cleanup':
                    self.assertIn('[REDACTED]', output)
                    self.assertNotIn(self.password[:20], output)
                    self.assertNotIn(self.password[20:], output)
                else:
                    self.assertIn(marker, output)

    def test_supplier_timeout_cleans_process_and_records_no_pass(self):
        with tempfile.TemporaryDirectory() as directory:
            marker = Path(directory) / 'pid'
            child = (f'import os,pathlib,time; pathlib.Path({str(marker)!r}).write_text(str(os.getpid())); '
                     'print("00:42 +1: All tests passed!"); time.sleep(30)')
            code, output = self.run_child(child, timeout=1, require_test_pass=True)
            self.assertEqual(code, 124)
            process = process_identity(int(marker.read_text()))
            self.assertTrue(process is None or process[0] == 'Z')
            self.assertIn('00:42 +1: All tests passed!', output)
            self.assertNotIn('PASS:', output)

    def test_supplier_runner_prefers_missing_device_failure_and_propagates_exit(self):
        for ready, expected in ((False, 2), (True, 17)):
            with self.subTest(ready=ready), tempfile.TemporaryDirectory() as directory:
                path, _ = self.supplier_fixture(directory)
                output = io.StringIO()
                with patch.dict(os.environ, BUILDPRO_ANDROID_SUITE='supplier',
                                BUILDPRO_E2E_DEFINES=str(path)), redirect_stdout(output), \
                     patch('run_android.wait_for_android', return_value=True), \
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
