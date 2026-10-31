"""Exercise the real pipe/process boundary, not merely a finite stderr payload."""
import json
import os
from pathlib import Path
import selectors
import signal
import subprocess
import sys
import tempfile
import time
import unittest

import dds_observer as observer


class DdsLifecycleTests(unittest.TestCase):
    def launch(self, payload, *, exit_code=0, long_running=True, handle_term=False):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        path = Path(folder.name)/'events'; path.touch(mode=0o600)
        child = ('import os,signal,sys\n'
                 + ('signal.signal(signal.SIGTERM,lambda *_:sys.exit(23))\n' if handle_term else '')
                 + 'os.write(2,'+repr(payload)+');os.close(2)\n'
                 + 'os.write(1,b"READY\\n")\n'
                 + ('sys.stdin.buffer.readline()\n' if long_running else '')
                 + 'sys.exit('+str(exit_code)+')\n')
        entry = ('import sys;from pathlib import Path;sys.path.insert(0,'+repr(str(Path(observer.__file__).parent))+');'
                 'import dds_observer as d;d.transport=lambda *_:None;'
                 'code=d.run_dds(sys.executable,["-c",'+repr(child)+'],Path('+repr(str(path))+'));'
                 # Mirror the installed dispatcher, including signal exit semantics.
                 'd.exit_like_child(code) if hasattr(d,"exit_like_child") else sys.exit(code)')
        process = subprocess.Popen([sys.executable, '-c', entry], stdin=subprocess.PIPE,
                                   stdout=subprocess.PIPE, stderr=subprocess.PIPE, start_new_session=True)
        birth = observer.identity(process.pid)
        def cleanup():
            try:
                if process.poll() is None:
                    process.communicate(b'finish\n', timeout=3)
                else: process.communicate(timeout=3)
            except (subprocess.TimeoutExpired, BrokenPipeError):
                now = observer.identity(process.pid)
                # Only this unreaped, birth-verified test session; never name-based signals.
                if now.get('startTicks') == birth.get('startTicks') and now.get('sid') == process.pid and now.get('pgrp') == process.pid:
                    os.killpg(process.pid, signal.SIGKILL)
                process.communicate(timeout=3)
        self.addCleanup(cleanup)
        self.assertEqual(self.read_until(process.stdout, b'\n', 3), b'READY\n')
        return process, path

    @staticmethod
    def read_until(stream, terminator, timeout):
        data = bytearray(); end = time.monotonic()+timeout
        with selectors.DefaultSelector() as selector:
            selector.register(stream, selectors.EVENT_READ)
            while time.monotonic() < end:
                if not selector.select(max(0, end-time.monotonic())): break
                chunk = os.read(stream.fileno(), 4096)
                if not chunk: return bytes(data)
                data.extend(chunk)
                if terminator is not None and data.endswith(terminator): return bytes(data)
        raise AssertionError('Stream did not reach the required boundary before the test deadline.')

    def startup(self, process, payload):
        # Like utf8.decoder -> json.decoder, require end-of-input, not a JSON prefix.
        wire = self.read_until(process.stderr, None, 1)
        self.assertEqual(wire, payload)
        if payload: self.assertEqual(json.loads(wire), json.loads(payload))
        self.assertIsNone(process.poll(), 'Long-running DDS must remain alive after startup EOF.')

    def test_started_closes_protocol_stream_while_service_remains_alive(self):
        payload = b'{"state":"started","ddsUri":"http://127.0.0.1:1/synthetic-private/"}'
        process, path = self.launch(payload)
        self.startup(process, payload)
        values = observer.summary(path)
        self.assertTrue(next(x for x in values if x['event']=='spawn')['ownedChild'])
        self.assertFalse(any(x['event']=='exit' for x in values))
        process.communicate(b'finish\n', timeout=3)
        self.assertEqual(process.returncode, 0)
        self.assertEqual(next(x for x in observer.summary(path) if x['event']=='exit')['code'], 0)
        self.assertNotIn('synthetic-private', path.read_text())

    def test_structured_error_reaches_caller_before_long_running_child_exits(self):
        payload = b'{"state":"error","error":"synthetic-private","ddsExceptionDetails":{"error_code":2}}'
        process, path = self.launch(payload, exit_code=7)
        self.startup(process, payload)
        process.communicate(b'finish\n', timeout=3)
        self.assertEqual(process.returncode, 7)
        self.assertEqual(next(x for x in observer.summary(path) if x['event']=='protocol')['category'], 'structured_error')

    def test_empty_early_exit_preserves_eof_and_original_exit(self):
        process, path = self.launch(b'', exit_code=9, long_running=False)
        _, wire = process.communicate(timeout=3)
        self.assertEqual(wire, b''); self.assertEqual(process.returncode, 9)
        self.assertEqual(next(x for x in observer.summary(path) if x['event']=='protocol')['category'], 'empty_stream')

    def test_launcher_cancellation_reaches_owned_child_and_reaps_it(self):
        payload = b'{"state":"started","ddsUri":"http://127.0.0.1:1/"}'
        process, path = self.launch(payload, handle_term=True)
        process.send_signal(signal.SIGTERM)
        process.wait(timeout=3)
        process.communicate(timeout=3)
        self.assertEqual(process.returncode, 23)
        values = observer.summary(path)
        self.assertEqual(next(x for x in values if x['event']=='exit')['code'], 23)
        child = next(x for x in values if x['event']=='spawn')
        self.assertFalse(observer.identity(child['childPid']))

    def test_shutdown_after_startup_eof_preserves_service_lifetime(self):
        payload = b'{"state":"started","ddsUri":"http://127.0.0.1:1/"}'
        process, path = self.launch(payload, handle_term=True)
        self.startup(process, payload)
        process.send_signal(signal.SIGTERM)
        process.wait(timeout=3); process.communicate(timeout=3)
        self.assertEqual(process.returncode, 23)
        values = observer.summary(path)
        self.assertEqual([x['event'] for x in values if x['event'] in {'stderr_eof','signal','exit'}],
                         ['stderr_eof','signal','exit'])

    def test_default_signal_exit_remains_a_signal_exit(self):
        process, path = self.launch(b'{"state":"started","ddsUri":"http://127.0.0.1:1/"}')
        process.send_signal(signal.SIGTERM)
        process.wait(timeout=3)
        process.communicate(timeout=3)
        self.assertEqual(process.returncode, -signal.SIGTERM)
        values = observer.summary(path)
        self.assertEqual(next(x for x in values if x['event']=='exit')['code'], -signal.SIGTERM)
        self.assertFalse(observer.identity(next(x for x in values if x['event']=='spawn')['childPid']))


if __name__ == '__main__': unittest.main()
