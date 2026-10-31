import io
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import dds_observer as observer


class DdsObservationTests(unittest.TestCase):
    def test_wire_categories_never_retain_error_uri_or_secret(self):
        secret = 'synthetic-private-value'
        structured = json.dumps({'state': 'error', 'error': secret+' http://127.0.0.1:5555/private-token/ errno = 111',
            'ddsExceptionDetails': {'error_code': 2, 'message': secret}}).encode()
        self.assertEqual(observer.protocol(structured), {'category': 'structured_error', 'code': 2, 'errno': 111})
        self.assertEqual(observer.protocol(b'\xff', final=True), {'category': 'utf8_error'})
        self.assertEqual(observer.protocol(b'not json '+secret.encode(), final=True), {'category': 'json_error'})
        self.assertEqual(observer.protocol(b'', final=True), {'category': 'empty_stream'})
        self.assertEqual(observer.protocol(b'[]'), {'category': 'unexpected_shape'})
        self.assertEqual(observer.protocol(b'x'*65537), {'category': 'oversized'})
        self.assertIsNone(observer.protocol(b'{"state":'))
        self.assertEqual(observer.protocol(b'{"state":"started","ddsUri":"http://127.0.0.1:1/secret/"}'), {'category': 'started'})

    def test_schema_refuses_unapproved_strings_argv_and_environment(self):
        for value in [{'event':'spawn','argv':'private'}, {'event':'protocol','category':'private'},
                      {'event':'exit','code':'private'}, {'event':'spawn','environment':{}}, {'event':'private'}]:
            with self.subTest(value=value), self.assertRaises(ValueError): observer.safe_event(value)

    def test_observer_preserves_protocol_bytes_and_original_exit(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'events'; path.touch(mode=0o600)
            for payload, code in [(b'{"state":"started","ddsUri":"http://127.0.0.1:1/private/"}',0),
                                  (b'{"state":"error","error":"synthetic-private","ddsExceptionDetails":{"error_code":2}}',1),
                                  (b'\xffprivate',7)]:
                path.write_bytes(b''); wire = []
                script = 'import os,sys;os.write(2,'+repr(payload)+');sys.exit('+str(code)+')'
                with patch.object(observer, 'transport'):
                    actual = observer.run_dds(sys.executable, ['-c', script], path, write=wire.append)
                self.assertEqual(actual, code);self.assertEqual(b''.join(wire), payload)
                values = observer.summary(path)
                self.assertTrue(next(x for x in values if x['event']=='spawn')['ownedChild'])
                self.assertEqual(next(x for x in values if x['event']=='exit')['code'],code)
                self.assertNotIn('private',json.dumps(values))

    def test_spawn_errno_is_typed_without_path_or_exception(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'events';path.touch(mode=0o600)
            code = observer.run_dds('/nonexistent/synthetic-private', [], path)
            self.assertEqual(code,127)
            self.assertEqual(observer.summary(path)[0]['category'],'ENOENT')
            self.assertNotIn('synthetic-private',path.read_text())

    def test_private_event_file_rejects_symlink_and_broad_permissions(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder)/'events';path.touch(mode=0o600)
            observer.private_file(path)
            link=Path(folder)/'link';link.symlink_to(path)
            with self.assertRaises(ValueError):observer.private_file(link)
            path.chmod(0o644)
            with self.assertRaises(ValueError):observer.private_file(path)

    def test_adb_diagnostics_classify_stderr_without_forwarding_it(self):
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'events';path.touch(mode=0o600)
            result=subprocess.CompletedProcess([],1,b'',b"error: device 'synthetic-private' not found")
            with patch.object(observer.subprocess,'run',return_value=result):observer.transport(path,0,'after_command')
            self.assertEqual({x['category'] for x in observer.summary(path)},{'missing'})
            self.assertNotIn('synthetic-private',path.read_text())

    def test_sdk_copy_refuses_unowned_or_accessible_directory_before_tool_access(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);root.chmod(0o755)
            with self.assertRaises(ValueError):observer.install({},root)
            root.chmod(0o700);link=root/'link';link.symlink_to(root,target_is_directory=True)
            with self.assertRaises(ValueError):observer.install({},link)


if __name__=='__main__':unittest.main()
