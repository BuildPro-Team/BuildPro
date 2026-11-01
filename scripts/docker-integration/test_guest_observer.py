import ast
import json
import os
from pathlib import Path
import shlex
import subprocess
import tempfile
import threading
import time
import tracemalloc
import unittest
from unittest.mock import patch

import guest_observer as guest


BOOT='12345678-1234-1234-1234-123456789abc'
OTHER='87654321-1234-1234-1234-123456789abc'


def frame(boot=BOOT,up='100.25',adbd='100,200,S',app='300,400,S'):
    return ('G1|'+boot+'|'+up+'|'+adbd+'|200,300,S|10123|'+app+'|400000|200000|0|500,600,S|12|1000|100').encode()


def proc_process(root,pid,name,uid,birth):
    path=root/str(pid);path.mkdir()
    (path/'comm').write_text(name+'\n');(path/'status').write_text('Name: private\nUid: '+str(uid)+' 0 0 0\nVmRSS: 123 kB\n')
    fields=['0']*50;fields[0]='S';fields[1]='1';fields[19]=str(birth);fields[11]='3';fields[12]='4'
    (path/'stat').write_text(str(pid)+' (private comm) '+' '.join(fields)+'\n')


class GuestObservationTests(unittest.TestCase):
    def test_stable_boot_uptime_and_births_have_no_private_uuid_output(self):
        model=guest.Model();model.add(guest.parse_frame(frame()));model.add(guest.parse_frame(frame(up='101.5')))
        value=model.frames[-1]
        self.assertEqual(value['boot'],'SAME');self.assertEqual(value['uptimeRelation'],'ADVANCED')
        self.assertEqual(value['adbd']['change'],'SAME');self.assertEqual(value['uptimeMs'],101500)
        self.assertNotIn(BOOT,json.dumps(guest.safe(list(model.frames))))

    def test_boot_change_is_not_mislabelled_as_same_boot_adbd_restart(self):
        model=guest.Model();model.add(guest.parse_frame(frame()));model.add(guest.parse_frame(frame(boot=OTHER,up='1.0',adbd='100,999,S')))
        value=model.frames[-1];self.assertEqual(value['boot'],'CHANGED');self.assertEqual(model.boot_changes,1)
        self.assertEqual(value['uptimeRelation'],'DECREASED');self.assertEqual(value['adbd']['change'],'UNKNOWN')

    def test_offline_recovery_preserves_last_valid_identity_without_inferred_death(self):
        model=guest.Model();model.add(guest.parse_frame(frame()));model.add(transport='OFFLINE')
        self.assertNotIn('adbd',model.frames[-1]);self.assertEqual(model.frames[-1]['boot'],'UNKNOWN')
        model.add(guest.parse_frame(frame(up='103.0')))
        self.assertEqual(model.recoveries,1);self.assertEqual(model.frames[-1]['adbd']['change'],'SAME')

    def test_process_pid_or_birth_change_after_recovery_is_explicit(self):
        for value in ['101,201,S','100,201,S']:
            model=guest.Model();model.add(guest.parse_frame(frame()));model.add(transport='MISSING')
            model.add(guest.parse_frame(frame(adbd=value)))
            self.assertEqual(model.frames[-1]['adbd']['change'],'CHANGED')

    def test_missing_process_or_boot_observation_is_unknown(self):
        model=guest.Model();model.add(guest.parse_frame(frame()));model.add(guest.parse_frame(frame(adbd='0,0,?',boot='-')))
        self.assertEqual(model.frames[-1]['adbd']['change'],'UNKNOWN')
        model.add(guest.parse_frame(frame()))
        self.assertEqual(model.frames[-1]['adbd']['change'],'SAME')

    def test_uptime_discontinuity_with_same_boot_is_recorded_not_explained(self):
        model=guest.Model();model.add(guest.parse_frame(frame()));model.add(guest.parse_frame(frame(up='1.0')))
        self.assertEqual(model.frames[-1]['uptimeRelation'],'DECREASED');self.assertEqual(model.boot_changes,0)

    def test_uptime_discontinuity_is_retained_when_boot_identity_is_inaccessible(self):
        model=guest.Model();model.add(guest.parse_frame(frame(boot='-')))
        model.add(guest.parse_frame(frame(boot='-',up='1.0')))
        self.assertEqual(model.frames[-1]['boot'],'UNKNOWN');self.assertEqual(model.frames[-1]['uptimeRelation'],'DECREASED')

    def test_schema_and_frame_budgets_refuse_raw_payload_and_invalid_values(self):
        for raw in [b'x'*2049,b'private',frame().replace(BOOT.encode(),b'http://127.0.0.1/private/'),frame().replace(b'400000',b'-2')]:
            with self.subTest(rawBytes=len(raw)),self.assertRaises((ValueError,UnicodeError)):guest.parse_frame(raw)
        for value in [{'_boot':BOOT},{'transport':'private'},list(range(49))]:
            with self.assertRaises(ValueError):guest.safe(value)

    def test_fixed_guest_shell_runs_on_synthetic_proc_and_binds_uid_comm_birth(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);(root/'sys/kernel/random').mkdir(parents=True)
            (root/'sys/kernel/random/boot_id').write_text(BOOT+'\n');(root/'uptime').write_text('100.25 0\n')
            (root/'meminfo').write_text('MemAvailable: 456 kB\nSwapFree: 123 kB\n');(root/'vmstat').write_text('oom_kill 2\n')
            proc_process(root,100,'adbd',2000,200);proc_process(root,200,'system_server',1000,300)
            proc_process(root,300,'buildpro_mobile',10123,400)
            program=guest.script(root,10123)
            result=subprocess.run(['/bin/sh','-c','sh -c '+shlex.quote(program)],input=b'S\nS\n',capture_output=True,timeout=5)
            self.assertEqual(result.returncode,0);values=[guest.parse_frame(line) for line in result.stdout.splitlines()]
            self.assertEqual(len(values),2);self.assertEqual(values[0]['adbd']['startTicks'],200)
            self.assertEqual(values[0]['app']['pid'],300);self.assertEqual(values[0]['oomKills'],2)
            self.assertEqual(values[0]['memAvailableKB'],456)

    def test_ambiguous_or_wrong_uid_guest_process_remains_unknown(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);proc_process(root,100,'adbd',2000,200);proc_process(root,101,'adbd',2000,201)
            proc_process(root,300,'buildpro_mobile',10124,400)
            result=subprocess.run(['/bin/sh','-c','sh -c '+shlex.quote(guest.script(root,10123))],input=b'S\n',capture_output=True,timeout=5)
            value=guest.parse_frame(result.stdout)
            self.assertEqual(value['adbd']['pid'],0);self.assertEqual(value['app']['pid'],0)
            self.assertEqual(value['uptimeMs'],-1)

    def test_production_package_uid_query_accepts_only_exact_package(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);proc=root/'proc';proc.mkdir();bin_dir=root/'bin';bin_dir.mkdir()
            proc_process(proc,300,'buildpro_mobile',10123,400)
            command=bin_dir/'cmd'
            env=dict(os.environ,PATH=str(bin_dir)+os.pathsep+os.environ['PATH'])
            for name,expected in [('com.buildpro.buildpro_mobile',300),('com.example.foreign',0)]:
                command.write_text('#!/bin/sh\nprintf "package:'+name+' uid:10123\\n"\n');command.chmod(0o700)
                result=subprocess.run(['/bin/sh','-c','sh -c '+shlex.quote(guest.script(proc))],input=b'S\n',capture_output=True,timeout=5,env=env)
                self.assertEqual(guest.parse_frame(result.stdout)['app']['pid'],expected)

    def test_adb_fragmented_status_offline_and_guard_have_no_reset_or_raw_error(self):
        class Wire:
            def __init__(self,data):self.data=bytearray(data)
            def sendall(self,data):pass
            def recv(self,count):value=bytes(self.data[:1]);del self.data[:1];return value
        guest.request(Wire(b'OKAY'),'host:transport:emulator-5554')
        error=b'device offline synthetic-private http://127.0.0.1/private/'
        with self.assertRaises(guest.Unavailable) as value:guest.request(Wire(b'FAIL'+f'{len(error):04x}'.encode()+error),'fixed')
        self.assertEqual(value.exception.category,'OFFLINE');self.assertNotIn('private',str(value.exception))
        with patch.object(guest.socket,'create_connection') as connect,self.assertRaises(guest.Unavailable):guest.Client(lambda:False).open()
        connect.assert_not_called()

    def test_history_and_parser_memory_are_bounded(self):
        tracemalloc.start()
        try:
            model=guest.Model()
            for i in range(2000):model.add(guest.parse_frame(frame(up=str(i)+'.0')))
            _,peak=tracemalloc.get_traced_memory()
        finally:tracemalloc.stop()
        self.assertEqual(len(model.frames),48);self.assertLessEqual(len(model.transitions),12)
        self.assertLess(peak,2_000_000);self.assertLess(len(json.dumps(guest.safe(list(model.frames)))),49152)

    def test_normal_stream_close_does_not_create_false_offline_event(self):
        class Client:
            def __init__(self,guard):self.stream=None;self.closed=threading.Event();self.n=0
            def open(self):self.stream=True
            def sample(self):
                self.n+=1
                if self.n==1:return guest.parse_frame(frame())
                self.closed.wait(2);raise OSError('synthetic-private')
            def close(self):self.stream=None;self.closed.set()
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);events=root/'events';events.touch(mode=0o600)
            with patch.object(guest,'Client',Client):
                monitor=guest.Monitor(None,events);monitor.start()
                deadline=time.monotonic()+2
                while monitor.model.first is None and time.monotonic()<deadline:time.sleep(.01)
                result=monitor.stop()
            self.assertFalse(monitor.thread.is_alive());self.assertEqual(result['result'],'OBSERVED')
            self.assertEqual(result['nonReadyObservations'],0);self.assertNotIn(BOOT,json.dumps(result))

    def test_reconnect_budget_stops_unknown_without_starting_a_server(self):
        class Client:
            def __init__(self,guard):self.stream=None
            def open(self):raise guest.Unavailable('OFFLINE')
            def close(self):pass
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);events=root/'events';events.touch(mode=0o600)
            with patch.object(guest,'Client',Client):
                monitor=guest.Monitor(None,events)
                with patch.object(guest.time,'monotonic',side_effect=range(0,10000,100)),patch.object(monitor.stop_event,'wait',return_value=False):
                    monitor.start();monitor.thread.join(timeout=2)
                result=monitor.stop()
            self.assertEqual(result['connectionAttempts'],8);self.assertEqual(result['stopReason'],'BUDGET')
            self.assertEqual(result['result'],'UNKNOWN');self.assertFalse(monitor.thread.is_alive())

    def test_production_code_never_invokes_adb_binary_or_process_mutations(self):
        tree=ast.parse(Path(guest.__file__).read_text());forbidden={'Popen','kill','killpg','send_signal','system'}
        self.assertFalse({n.func.attr for n in ast.walk(tree) if isinstance(n,ast.Call) and isinstance(n.func,ast.Attribute)}&forbidden)
        script='\n'.join(line for line in guest.script().splitlines() if not line.lstrip().startswith('#'))
        self.assertNotIn('/cmdline',script);self.assertNotIn('/environ',script)
        self.assertNotIn('logcat',script);self.assertNotIn('kill-server',script);self.assertNotIn('pidof',script)


if __name__=='__main__':unittest.main()
