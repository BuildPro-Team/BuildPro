import json
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import tempfile
import subprocess
import unittest
from unittest.mock import patch
import verify


class AdapterSafetyTests(unittest.TestCase):
    values = {'BUILDPRO_PROJECT': 'buildpro-docker-abcdef123456', 'BUILDPRO_DATABASE': 'buildpro_test_docker_abcdef123456',
              'BUILDPRO_BIND_ADDRESS': '127.0.0.1', 'BUILDPRO_HTTPS_PORT': '8443'}
    fixture = {'dockerProject': values['BUILDPRO_PROJECT'], 'dockerDatabase': values['BUILDPRO_DATABASE'], 'integrationRun': '123-1'}

    def test_rejects_wrong_project_database_run_and_legacy_marker(self):
        verify.contract(self.fixture, self.values, '123-1')
        for key in self.fixture:
            with self.subTest(key=key), self.assertRaises(ValueError):
                verify.contract(self.fixture | {key: 'wrong'}, self.values, '123-1')
        with self.assertRaises(ValueError):
            verify.contract(self.fixture | {'disposableDatabase': 'buildpro_test_clients18'}, self.values, '123-1')

    def test_refuses_lan_or_other_port_or_unrelated_database(self):
        for key, value in [('BUILDPRO_BIND_ADDRESS', '0.0.0.0'), ('BUILDPRO_HTTPS_PORT', '55518'),
                           ('BUILDPRO_DATABASE', 'buildpro_dev'), ('BUILDPRO_PROJECT', 'another')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                verify.contract(self.fixture, self.values | {key: value}, '123-1')

    def test_requires_disposable_ci_run_identity(self):
        for env in ({}, {'GITHUB_ACTIONS': 'true'}, {'GITHUB_ACTIONS': 'true', 'GITHUB_RUN_ID': 'untrusted', 'GITHUB_RUN_ATTEMPT': '1'}):
            with patch.dict(os.environ, env, clear=True), self.assertRaises(ValueError): verify.run_identity()
        with patch.dict(os.environ, {'GITHUB_ACTIONS': 'true', 'GITHUB_RUN_ID': '123', 'GITHUB_RUN_ATTEMPT': '1'}, clear=True):
            self.assertEqual(verify.run_identity(), '123-1')

    def test_private_fixture_rejects_public_modes_and_symlink(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder); path = root/'fixture.json'; path.write_text(json.dumps({'safe': True})); path.chmod(0o600)
            self.assertEqual(verify.private(path), {'safe': True})
            path.chmod(0o644)
            with self.assertRaises(ValueError): verify.private(path)
            path.chmod(0o600); link = root/'link.json'; link.symlink_to(path)
            with self.assertRaises(ValueError): verify.private(link)
            root.chmod(0o755)
            with self.assertRaises(ValueError): verify.private(path)

    def test_browser_call_logs_are_suppressed_and_fixed_results_are_redacted(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder); fixture = root/'integration-fixture.json'
            password = 'synthetic-private-'+'z'*32
            fixture.write_text(json.dumps({'password': password})); fixture.chmod(0o600)
            result = subprocess.CompletedProcess([], 0, 'raw call log '+password+'\nPASS: synthetic result '+password+'\n', 'Error: filled secret '+password)
            output = io.StringIO()
            with patch.object(verify.stack, 'PRIVATE', root), patch.object(verify.subprocess, 'run', return_value=result), redirect_stdout(output):
                verify.browser(['node', 'synthetic-test'], 1)
            self.assertNotIn(password, output.getvalue()); self.assertNotIn('raw call log', output.getvalue())
            self.assertIn('PASS: synthetic result [REDACTED]', output.getvalue())

    def test_backend_diagnostics_preserve_counts_names_and_categories_without_values(self):
        secret = 'synthetic-private-value'
        value = verify.backend_diagnostics('Passed! - Failed: 0, Passed: 147, Skipped: 0\n'
            +'[xUnit.net] BuildPro.Tests.SyntheticFailure(secret="'+secret+'") [FAIL]\n'
            +'The specified /src/bin/Debug/test.deps.json does not exist. '+secret, 129)
        self.assertEqual(value['failedMethods'], ['BuildPro.Tests.SyntheticFailure'])
        self.assertEqual(value['testCountsFailedPassedSkipped'], [('0', '147', '0')])
        self.assertTrue(value['debugArtifactMissing'])
        self.assertNotIn(secret, json.dumps(value))

    def test_authentication_window_really_elapses_without_restarting_or_replaying(self):
        now = [0.0]
        def sleep(seconds): now[0] += seconds
        with patch.object(verify, 'run_identity', return_value='123-1'), patch.object(verify.time, 'monotonic', side_effect=lambda: now[0]), patch.object(verify.time, 'sleep', side_effect=sleep), patch.object(verify, 'compose') as compose, patch.object(verify, 'browser') as browser, redirect_stdout(io.StringIO()):
            verify.authentication_quiescence()
        self.assertEqual(now[0], 300)
        compose.assert_not_called(); browser.assert_not_called()


if __name__ == '__main__': unittest.main()
