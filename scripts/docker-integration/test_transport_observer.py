import ast
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

import dds_observer
import transport_observer as observer


def fixture_process(root, pid=123, ticks=456, executable=None):
    path = root/str(pid); path.mkdir(); (path/'fd').mkdir()
    fields = ['0']*50; fields[0]='S'; fields[1]='1'; fields[2]=fields[3]=str(pid); fields[19]=str(ticks)
    (path/'stat').write_text(str(pid)+' (synthetic-private-name) '+' '.join(fields))
    if executable: (path/'exe').symlink_to(executable)
    (path/'fd/7').symlink_to('socket:[321]')
    return path


class TransportObservationTests(unittest.TestCase):
    def test_process_exit_status_and_pidfd_are_observed_without_reaping(self):
        child = subprocess.Popen([sys.executable, '-c', 'import time;time.sleep(30)'])
        self.addCleanup(lambda: child.poll() is None and (child.terminate(), child.wait(timeout=3)))
        birth=observer.process(child.pid);anchor=observer.Anchor(birth);self.addCleanup(anchor.close)
        self.assertEqual(anchor.sample()['state'],'alive')
        child.terminate()
        deadline=time.monotonic()+3
        while time.monotonic()<deadline:
            if os.waitid(os.P_PID,child.pid,os.WEXITED|os.WNOHANG|os.WNOWAIT):break
            time.sleep(.01)
        value=anchor.sample()
        self.assertEqual(value['state'],'zombie');self.assertEqual(value['exitCode'],-signal.SIGTERM)
        child.wait(timeout=3)
        self.assertEqual(anchor.sample()['state'],'exited' if anchor.had_fd else 'missing')

    def test_discovery_requires_sdk_executable_uid_and_exact_listener(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);exe=root/'qemu';exe.touch();fixture_process(root,executable=exe)
            table=[(5554,'0A','321')]
            self.assertEqual(observer.discover({exe},5554,table,root)['pid'],123)
            self.assertIsNone(observer.discover({root/'wrong'},5554,table,root))
            self.assertIsNone(observer.discover({exe},5554,table,root,os.getuid()+1))
            self.assertIsNone(observer.discover({exe},5554,[(5554,'0A','999')],root))
            fixture_process(root,pid=124,executable=exe)
            self.assertIsNone(observer.discover({exe},5554,table,root))

    def test_birth_identity_change_is_not_an_exit_status(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);path=fixture_process(root);birth=observer.process(123,root);anchor=observer.Anchor(birth,root)
            (path/'stat').write_text((path/'stat').read_text().replace('456','789'))
            self.assertEqual(anchor.sample(),{'state':'identity_changed'})
            self.assertNotIn('synthetic-private',json.dumps(birth))

    def test_zero_protected_wait_status_is_explicitly_unknown(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);path=fixture_process(root)
            fields=(path/'stat').read_text().rsplit(') ',1)[1].split();fields[0]='Z'
            (path/'stat').write_text('123 (private) '+' '.join(fields))
            value=observer.process(123,root)
            self.assertEqual(value['state'],'zombie');self.assertNotIn('exitCode',value)

    def test_socket_parser_never_returns_addresses_or_unrestricted_states(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);(root/'net').mkdir()
            (root/'net/tcp').write_text('header\n0: 0100007F:15B2 00000000:0000 0A 0 0 0 1000 0 321\n'
                                      '1: 0100007F:82BD 0100007F:1234 01 0 0 0 1000 0 322\n'
                                      '2: 0100007F:15B2 00000000:0000 06 0 0 0 1000 0 323\n')
            self.assertEqual(observer.sockets(root),[(5554,'0A','321'),(33469,'01','322')])
            self.assertIsNone(observer.sockets(root/'absent'))

    def test_numeric_counters_pressure_and_missing_data_never_retain_text(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);file=root/'data'
            file.write_text('oom 2\noom_kill 1\npassword synthetic-private\nother 999\n')
            self.assertEqual(observer.counters(file,('oom','oom_kill','missing')),{'oom':2,'oom_kill':1,'missing':-1})
            file.write_text('some avg10=0.00 avg60=0.00 avg300=0.00 total=1234\n')
            self.assertEqual(observer.pressure(file),1234)
            self.assertEqual(observer.pressure(root/'absent'),-1)
            self.assertEqual(observer.counters(root/'absent',('oom',)),{'oom':-1})
            self.assertEqual(observer.number('synthetic-private'),-1)

    def test_cgroup_path_cannot_escape_kernel_root(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);proc=root/'proc';cg=root/'cgroup';(proc/'123').mkdir(parents=True);cg.mkdir()
            file=proc/'123/cgroup';file.write_text('0::/job\n')
            self.assertEqual(observer.cgroup(123,proc,cg),cg/'job/memory.events')
            file.write_text('0::/../../synthetic-private\n')
            self.assertEqual(observer.cgroup(123,proc,cg),cg/'unavailable')

    def test_cached_qemu_oom_counters_survive_process_disappearance(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);events=root/'events';events.write_text('oom 7\noom_kill 3\n')
            value=observer.resources(root,999999999,events)
            self.assertEqual(value['qemuOom'],7);self.assertEqual(value['qemuOomKill'],3)
            self.assertEqual(value['qemuRssKB'],-1)

    def test_safe_schema_rejects_paths_payloads_argv_and_unbounded_lists(self):
        for value in [{'argv':[]},{'result':'synthetic-private'}, {'pid':2**64}, list(range(49)), {'state':{'error':'private'}}]:
            with self.subTest(value=type(value).__name__),self.assertRaises(ValueError):observer.safe(value)

    def test_monitor_bounds_samples_protocols_output_and_closes_thread(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);events=root/'events';events.touch(mode=0o600)
            dds_observer.append(events,event='vm_tcp',category='connected',port=33469,phase='launch')
            dds_observer.append(events,event='protocol',category='structured_error',code=2)
            metrics={key:2**62 for key in ('memAvailableKB','swapFreeKB','diskFreeBytes','cpuTicks','ioWaitTicks',
                     'hostOom','hostOomKill','observerOom','observerOomKill','qemuOom','qemuOomKill',
                     'cpuPressureUs','memoryPressureUs','ioPressureUs','qemuRssKB','qemuSwapKB')}
            with patch.object(observer,'sockets',return_value=[]),patch.object(observer,'discover',return_value=None),patch.object(observer,'resources',return_value=metrics):
                monitor=observer.Monitor({},events,root)
                for _ in range(75):monitor.capture()
                monitor.start();result=monitor.stop()
            self.assertEqual(result['result'],'OBSERVED');self.assertFalse(monitor.thread.is_alive())
            self.assertEqual(len(result['samples']),48);self.assertLessEqual(len(result['transitions']),12)
            self.assertEqual(len(result['onProtocol']),1);self.assertEqual(result['onProtocol'][0]['protocolCode'],2)
            self.assertEqual(result['processes'],{'qemu':None,'adbServer':None})
            self.assertEqual(result['final']['qemu']['state'],'unknown')
            self.assertLess(len(json.dumps(result)),65536)

    def test_probe_failure_is_unavailable_without_unfiltered_exception(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);events=root/'events';events.touch(mode=0o600)
            with patch.object(observer,'sockets',return_value=None),patch.object(observer,'discover',return_value=None):
                monitor=observer.Monitor({},events,root)
                with patch.object(monitor,'capture',side_effect=ValueError('synthetic-private http://127.0.0.1/private/')):
                    monitor.start();monitor.thread.join(timeout=2);result=monitor.stop()
            self.assertEqual(result['result'],'UNAVAILABLE');self.assertNotIn('private',json.dumps(result))

    def test_monitor_has_no_process_mutations_network_or_adb_invocations(self):
        tree=ast.parse(Path(observer.__file__).read_text())
        forbidden={'kill','killpg','send_signal','Popen','run','connect','create_connection'}
        calls={node.func.attr for node in ast.walk(tree) if isinstance(node,ast.Call) and isinstance(node.func,ast.Attribute)}
        self.assertFalse(calls & forbidden)
        self.assertFalse(any(isinstance(node,ast.Constant) and isinstance(node.value,str) and
                             (node.value.strip('/') in {'cmdline','environ'} or node.value.endswith(('/cmdline','/environ')))
                             for node in ast.walk(tree)))


if __name__=='__main__':unittest.main()
