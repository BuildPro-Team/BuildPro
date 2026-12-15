"""Regression cases for destructive-operation boundaries and real TLS preparation."""
import contextlib
import io
import json
import os
from pathlib import Path
import ssl
import sys
import tempfile
import unittest
from unittest.mock import patch
import stack


class StackSafetyTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name) / 'private'
        self.patch = patch.object(stack, 'PRIVATE', self.root)
        self.patch.start()

    def tearDown(self):
        self.patch.stop()
        self.temp.cleanup()

    def record(self):
        self.root.mkdir()
        values = {'BUILDPRO_PROJECT': 'buildpro-docker-123456abcdef', 'BUILDPRO_DATABASE': 'buildpro_test_docker_123456abcdef', 'BUILDPRO_DATABASE_USER': 'buildpro_123456abcdef'}
        (self.root / '.env').write_text(''.join(f'{key}={value}\n' for key, value in values.items()))
        (self.root / 'owner.json').write_text(json.dumps({'project': values['BUILDPRO_PROJECT'], 'database': values['BUILDPRO_DATABASE'], 'owner': values['BUILDPRO_DATABASE_USER']}))
        return values

    def test_existing_configuration_cannot_rotate_password_or_identity(self):
        self.record()
        with patch.object(stack, 'run') as run, self.assertRaises(ValueError):
            stack.prepare(8443)
        run.assert_not_called()

    def test_invalid_port_and_wildcard_lan_cannot_create_configuration(self):
        for port, address in [(443, None), (65536, None), (8443, '0.0.0.0'), (8443, '8.8.8.8')]:
            with self.subTest(port=port, address=address), self.assertRaises(ValueError):
                stack.prepare(port, address)
            self.assertFalse(self.root.exists())

    def test_owner_mismatch_blocks_docker_access(self):
        self.record()
        (self.root / 'owner.json').write_text(json.dumps({'project': 'other', 'database': 'buildpro_dev', 'owner': 'other'}))
        with self.assertRaises(ValueError): stack.settings()

    def test_database_prefix_is_not_volume_ownership(self):
        with self.assertRaises(ValueError):
            stack.assert_volume({'Name': 'buildpro_test_innocent', 'Labels': {}}, 'buildpro-docker-123456abcdef', 'postgres_data')

    def test_cross_project_and_wrong_role_volumes_are_refused(self):
        labels = {'io.buildpro.owner': 'buildpro-docker-123456abcdef', 'io.buildpro.disposable': 'true', 'com.docker.compose.project': 'another-project', 'com.docker.compose.volume': 'postgres_data'}
        with self.assertRaises(ValueError): stack.assert_volume({'Labels': labels}, 'buildpro-docker-123456abcdef', 'postgres_data')
        labels['com.docker.compose.project'] = labels['io.buildpro.owner']
        with self.assertRaises(ValueError): stack.assert_volume({'Labels': labels}, labels['io.buildpro.owner'], 'protection_keys')

    def test_no_destructive_call_without_exact_confirmation(self):
        self.record()
        with patch.object(stack, 'run') as run, patch.object(stack, 'compose') as compose:
            for confirmation in (None, '', 'buildpro-docker-another'):
                with self.assertRaises(ValueError): stack.destroy(confirmation)
            run.assert_not_called()
            compose.assert_not_called()

    def test_unexpected_volume_blocks_down_before_any_removal(self):
        values = self.record()
        with patch.object(stack, 'run', side_effect=['owned-volume\n', json.dumps([{'Labels': {'com.docker.compose.volume': 'unrelated'}}])]), patch.object(stack, 'compose') as compose:
            with self.assertRaises(ValueError): stack.destroy(values['BUILDPRO_PROJECT'])
            compose.assert_not_called()

    def test_inherited_secret_and_compose_overrides_are_removed(self):
        with patch.dict(os.environ, {'BUILDPRO_TEST_CONNECTION_STRING': 'not-a-target', 'COMPOSE_FILE': 'untrusted', 'COMPOSE_PROJECT_NAME': 'unrelated'}):
            values = stack.docker_env()
            self.assertFalse(any(key.startswith(('BUILDPRO_', 'COMPOSE_')) for key in values))

    def test_remote_docker_context_is_refused(self):
        with patch.dict(os.environ, {'DOCKER_HOST': 'tcp://remote.invalid:2375'}), patch.object(stack.shutil, 'which', return_value='/bin/docker'), patch.object(stack, 'run') as run:
            with self.assertRaises(ValueError): stack.check_local_engine()
            run.assert_not_called()

    def test_context_precedence_cannot_hide_remote_engine_behind_local_host(self):
        context = [{'Endpoints': {'docker': {'Host': 'ssh://remote.invalid'}}}]
        with patch.dict(os.environ, {'DOCKER_CONTEXT': 'remote', 'DOCKER_HOST': 'unix:///var/run/docker.sock'}), patch.object(stack.shutil, 'which', return_value='/bin/docker'), patch.object(stack, 'run', return_value=json.dumps(context)) as run:
            with self.assertRaises(ValueError): stack.check_local_engine()
            run.assert_called_once()

    def test_operator_failure_reports_only_fixed_phase_and_blocks_dependents(self):
        error = stack.subprocess.CalledProcessError(1, ['docker'], output='FAIL: container operation phase=database-isolation; blocked.\nprivate-untrusted-diagnostic')
        with patch.object(stack, 'ownership'), patch.object(stack, 'compose', side_effect=error):
            with self.assertRaisesRegex(ValueError, '^Guarded migrate failed at database-isolation; dependent checks are blocked.$'):
                stack.operation('migrate')

    @unittest.skipUnless(sys.platform.startswith('linux'), 'SELinux is a Linux host boundary.')
    def test_selinux_labels_only_owned_mount_files_and_refuses_symlinks(self):
        enforce = Path(self.temp.name) / 'enforce'
        enforce.write_text('1')
        self.root.mkdir(mode=0o700)
        for name in stack.MOUNTED_FILES:
            (self.root / name).touch()
        ca_key = self.root / 'ca.key'
        ca_key.touch()
        with patch.object(stack, 'SELINUX_ENFORCE', enforce), patch.object(stack, 'run') as run:
            stack.label_selinux_mounts()
            run.assert_called_once_with(
                ['chcon', '-h', '-t', 'container_file_t', '--', *(self.root / name for name in stack.MOUNTED_FILES)],
                quiet=True,
            )
            run.reset_mock()
            mounted = self.root / 'server.key'
            mounted.unlink()
            mounted.symlink_to(ca_key)
            with self.assertRaisesRegex(ValueError, 'owned regular Docker mount files'):
                stack.label_selinux_mounts()
            run.assert_not_called()

    def test_prepare_generates_valid_ca_and_never_prints_secrets(self):
        output = io.StringIO()
        with contextlib.redirect_stdout(output): stack.prepare(8443)
        settings = stack.settings()
        ssl.create_default_context(cafile=str(self.root / 'ca.crt'))
        stack.run(['openssl', 'verify', '-CAfile', self.root / 'ca.crt', '-verify_hostname', 'api', self.root / 'server.crt'], quiet=True)
        stack.run(['openssl', 'verify', '-CAfile', self.root / 'ca.crt', '-verify_hostname', 'localhost', self.root / 'server.crt'], quiet=True)
        password = (self.root / 'database-password').read_text()
        api = json.loads((self.root / 'api-configuration.json').read_text())
        operator = json.loads((self.root / 'operator-configuration.json').read_text())
        self.assertTrue(api['ConnectionStrings']['BuildPro'] == operator['RuntimeConnection'])
        self.assertTrue(api['ConnectionStrings']['BuildPro'] != operator['ConnectionStrings']['BuildPro'])
        self.assertTrue(password not in api['ConnectionStrings']['BuildPro'])
        self.assertIn('NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS', (self.root / 'database-initial-roles.sql').read_text())
        self.assertIn('GRANT pg_read_all_settings TO', (self.root / 'database-initial-roles.sql').read_text())
        self.assertTrue(any(line == 'REVOKE CONNECT, TEMPORARY ON DATABASE postgres, template1 FROM PUBLIC;'
                            for line in (self.root / 'database-initial-roles.sql').read_text().splitlines()))
        self.assertNotIn(password, output.getvalue())
        self.assertNotIn('PRIVATE KEY', output.getvalue())
        self.assertTrue(settings['BUILDPRO_DATABASE'].startswith('buildpro_test_docker_'))
        if os.name != 'nt':
            self.assertEqual(self.root.stat().st_mode & 0o777, 0o700)
            self.assertEqual((self.root / 'ca.key').stat().st_mode & 0o777, 0o600)


class MobileSmokeIdentityTests(unittest.TestCase):
    def test_graduation_stack_uses_uninvited_supplier_for_mobile_smoke(self):
        identity = {'email': 'uninvited@buildpro.test', 'password': 'u' * 43}
        fixture = {'email': 'demo@buildpro.test', 'password': 'd' * 43,
                   'graduationAccounts': {
                       'uninvitedSupplier': identity,
                       'procurementOfficer': {'email': 'procurement@buildpro.test', 'password': 'p' * 43},
                   }}
        self.assertIs(identity, stack.mobile_smoke_identity(fixture))

    def test_graduation_stack_falls_back_to_procurement_when_no_uninvited_account(self):
        identity = {'email': 'procurement@buildpro.test', 'password': 'p' * 43}
        fixture = {'graduationAccounts': {'procurementOfficer': identity}}
        self.assertIs(identity, stack.mobile_smoke_identity(fixture))

    def test_basic_demo_stack_keeps_legacy_mobile_smoke_identity(self):
        fixture = {'email': 'demo@buildpro.test', 'password': 'd' * 43}
        self.assertIs(fixture, stack.mobile_smoke_identity(fixture))


if __name__ == '__main__': unittest.main()
