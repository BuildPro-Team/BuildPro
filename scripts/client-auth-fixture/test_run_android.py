import base64
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import signal
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

import stop

from run_android import redact, run_command


class NativeRunnerTests(unittest.TestCase):
    password = 'synthetic-private-fixture-' + 'z' * 24

    def run_child(self, code, timeout=3, interrupted=lambda: 0):
        output = io.StringIO()
        result = run_command([sys.executable, '-u', '-c', code], cwd=Path.cwd(),
                             env=os.environ.copy(), password=self.password,
                             label='synthetic test process', timeout=timeout,
                             interrupted=interrupted, heartbeat=.1,
                             emit=lambda line: print(line, file=output))
        return result, output.getvalue()

    def test_redacts_raw_encoded_and_header_credentials(self):
        encoded = base64.b64encode(('BUILDPRO_E2E_PASSWORD=' + self.password).encode()).decode()
        for value in [self.password, encoded, 'x' * 43]:
            self.assertNotIn(value, redact('diagnostic ' + value, self.password))
        self.assertEqual(redact('Authorization: Bearer private', self.password), '[credential-bearing diagnostic line suppressed]')
        self.assertEqual(redact('-DBUILDPRO_E2E_PASSWORD=private', self.password), '[credential-bearing diagnostic line suppressed]')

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


if __name__ == '__main__':
    unittest.main()
