"""Fail-closed Docker-to-Android fixture checks, no Docker device required."""
import unittest

from run_android import make_defines, validate_docker_identity


class NativeDockerFixtureTests(unittest.TestCase):
    def setUp(self):
        self.values = {
            'BUILDPRO_PROJECT': 'buildpro-docker-123456abcdef',
            'BUILDPRO_HTTPS_PORT': '8443',
            'BUILDPRO_BIND_ADDRESS': '127.0.0.1',
        }
        self.identity = {'email': 'docker-demo@buildpro.test', 'password': 'p' * 40}
        self.ca = b'-----BEGIN CERTIFICATE-----\nSYNTHETIC\n-----END CERTIFICATE-----\n'

    def test_pinned_https_endpoint_disposable_identity_and_public_ca(self):
        data = make_defines(self.values, self.identity, self.ca)
        self.assertEqual(data['BUILDPRO_E2E_API'], 'https://localhost:8443')
        self.assertEqual(data['BUILDPRO_E2E_DISPOSABLE'], 'buildpro_test_docker_native')
        self.assertEqual(data['BUILDPRO_E2E_EMAIL'], self.identity['email'])
        self.assertNotIn(self.identity['password'], data['BUILDPRO_E2E_CA_BASE64'])

    def test_wrong_network_bind_port_or_unowned_project_rejected(self):
        for key, bad in [('BUILDPRO_BIND_ADDRESS', '0.0.0.0'),
                         ('BUILDPRO_HTTPS_PORT', '9443'),
                         ('BUILDPRO_PROJECT', 'buildpro_dev')]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate_docker_identity({**self.values, key: bad}, self.identity)

    def test_non_synthetic_or_weak_account_rejected(self):
        for candidate in [{'email': 'admin@example.com', 'password': 'p' * 40},
                          {'email': 'docker-demo@buildpro.test', 'password': 'weak'}]:
            with self.subTest(candidate=candidate['email']), self.assertRaises(ValueError):
                validate_docker_identity(self.values, candidate)

    def test_missing_or_non_pem_ca_rejected(self):
        for data in [b'', b'not a certificate']:
            with self.subTest(data=data), self.assertRaises(ValueError):
                make_defines(self.values, self.identity, data)


if __name__ == '__main__':
    unittest.main()
