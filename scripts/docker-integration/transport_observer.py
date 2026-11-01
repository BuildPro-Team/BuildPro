"""Read-only, bounded Authentication transport/resource observations.

No process signals, adb commands, network connections, argv/environment reads,
device/kernel logs, executable paths or raw DDS protocol enter public results.
"""
from collections import deque
import json
import os
from pathlib import Path
import select
import shutil
import threading
import time

import dds_observer


def number(value):
    try:
        result = int(value)
        return result if 0 <= result < 2**63 else -1
    except (ValueError, TypeError): return -1


def counters(path, allowed):
    try:
        lines = Path(path).read_text().splitlines()
    except OSError: return {key: -1 for key in allowed}
    values = {}
    for line in lines:
        fields = line.replace(':', ' ').split()
        if len(fields) >= 2 and fields[0] in allowed: values[fields[0]] = number(fields[1])
    return {key: values.get(key, -1) for key in allowed}


def process(pid, proc=Path('/proc')):
    try:
        values = (proc/str(pid)/'stat').read_text().rsplit(') ', 1)[1].split()
        result = dict(pid=pid, ppid=int(values[1]), pgrp=int(values[2]), sid=int(values[3]), startTicks=int(values[19]))
        result['state'] = 'zombie' if values[0] in {'Z', 'X'} else 'alive'
        # A protected proc field can read as zero when access is denied. Never
        # promote an ambiguous zero into a proven successful non-child exit.
        if result['state'] == 'zombie' and len(values) > 49 and int(values[49]) != 0:
            result['exitCode'] = os.waitstatus_to_exitcode(int(values[49]))
        return result
    except (OSError, ValueError, IndexError): return None


def sockets(proc=Path('/proc')):
    """Only socket state/port/inode, never addresses or packet contents."""
    result = []
    readable = False
    for kind in ('tcp', 'tcp6'):
        try: lines = (proc/'net'/kind).read_text().splitlines()[1:]; readable = True
        except OSError: continue
        for line in lines[:16384]:
            try:
                fields = line.split(); port = int(fields[1].split(':')[1], 16)
                if fields[3] in {'0A', '01'}: result.append((port, fields[3], fields[9]))
            except (IndexError, ValueError): continue
    return result if readable else None


def discover(executables, port, table, proc=Path('/proc'), uid=None):
    """Require SDK executable + UID + exact listener inode, not process name."""
    if table is None: return None
    uid = os.getuid() if uid is None else uid
    inodes = {inode for local, state, inode in table if local == port and state == '0A'}
    matches = []
    for entry in list(proc.iterdir())[:4096]:
        if not entry.name.isdigit(): continue
        try:
            if entry.stat().st_uid != uid or (entry/'exe').resolve() not in executables: continue
            if not any(os.readlink(fd) in {'socket:['+inode+']' for inode in inodes}
                       for fd in list((entry/'fd').iterdir())[:256]): continue
            item = process(int(entry.name), proc)
            if item: matches.append(item)
        except OSError: continue
    return matches[0] if len(matches) == 1 else None


class Anchor:
    def __init__(self, value, proc=Path('/proc')):
        self.value = value; self.proc = proc; self.fd = None
        if value and proc == Path('/proc'):
            try: self.fd = os.pidfd_open(value['pid'])
            except (OSError, AttributeError): pass
            now = process(value['pid'], proc)
            if self.fd is not None and (not now or now['startTicks'] != value['startTicks']): self.close()
        self.had_fd = self.fd is not None

    def sample(self):
        if not self.value: return {'state': 'unknown'}
        now = process(self.value['pid'], self.proc)
        if now and now['startTicks'] != self.value['startTicks']: return {'state': 'identity_changed'}
        if now and now['state'] == 'zombie': return {key: now[key] for key in ('state', 'exitCode') if key in now}
        exited = self.fd is not None and bool(select.select([self.fd], [], [], 0)[0])
        return {'state': 'exited' if exited else 'missing' if not now else 'alive'}

    def close(self):
        if self.fd is not None: os.close(self.fd); self.fd = None


def cgroup(pid, proc=Path('/proc'), root=Path('/sys/fs/cgroup')):
    try:
        for line in (proc/str(pid)/'cgroup').read_text().splitlines():
            if line.startswith('0::'):
                path = (root/line[3:].lstrip('/')).resolve()
                if path.is_relative_to(root.resolve()): return path/'memory.events'
    except OSError: pass
    return root/'unavailable'


def pressure(path):
    try:
        for line in Path(path).read_text().splitlines():
            fields = line.split()
            if fields[0] == 'some':
                return number(next(item[6:] for item in fields[1:] if item.startswith('total=')))
    except (OSError, IndexError, StopIteration): pass
    return -1


def resources(directory, qemu_pid=None, qemu_events=None):
    memory = counters('/proc/meminfo', ('MemAvailable', 'SwapFree'))
    metrics = dict(memAvailableKB=memory['MemAvailable'], swapFreeKB=memory['SwapFree'])
    try: metrics['diskFreeBytes'] = shutil.disk_usage(directory).free
    except OSError: metrics['diskFreeBytes'] = -1
    try:
        fields = Path('/proc/stat').read_text().splitlines()[0].split()[1:9]
        metrics['cpuTicks'] = sum(map(int, fields)); metrics['ioWaitTicks'] = int(fields[4]); metrics['idleTicks'] = int(fields[3])
    except (OSError, ValueError, IndexError): metrics.update(cpuTicks=-1, ioWaitTicks=-1, idleTicks=-1)
    for scope, path in [('host', Path('/sys/fs/cgroup/memory.events')), ('observer', cgroup(os.getpid())),
                        ('qemu', qemu_events if qemu_events else cgroup(qemu_pid) if qemu_pid else Path('/nonexistent'))]:
        values = counters(path, ('oom', 'oom_kill'))
        metrics[scope+'Oom'] = values['oom']; metrics[scope+'OomKill'] = values['oom_kill']
    for name in ('cpu', 'memory', 'io'): metrics[name+'PressureUs'] = pressure('/proc/pressure/'+name)
    if qemu_pid:
        values = counters('/proc/'+str(qemu_pid)+'/status', ('VmRSS', 'VmSwap'))
        metrics.update(qemuRssKB=values['VmRSS'], qemuSwapKB=values['VmSwap'])
    return metrics


# Every public key/string is allowlisted; unknown/missing numbers use -1.
KEYS = set('result intervalMs samples sampleCount elapsedMs maxSampleUs maxGapMs observerCpuUs setupCpuUs sharedCgroup baseline final transitions onProtocol processes qemu adbServer pid ppid pgrp sid startTicks state exitCode pidfd timeNs vmListener vmEstablished consoleListener adbListener ddsCount protocolCode memAvailableKB swapFreeKB diskFreeBytes cpuTicks idleTicks ioWaitTicks hostOom hostOomKill observerOom observerOomKill qemuOom qemuOomKill cpuPressureUs memoryPressureUs ioPressureUs qemuRssKB qemuSwapKB'.split())
STRINGS = {'OBSERVED', 'UNAVAILABLE', 'alive', 'exited', 'missing', 'zombie', 'identity_changed', 'unknown'}


def safe(value):
    if type(value) is int and -255 <= value < 2**63: return value
    if type(value) is bool or value is None: return value
    if isinstance(value, str) and value in STRINGS: return value
    if isinstance(value, list) and len(value) <= 48: return [safe(item) for item in value]
    if isinstance(value, dict) and set(value) <= KEYS: return {key: safe(item) for key, item in value.items()}
    raise ValueError('Unapproved transport diagnostic value.')


class Monitor:
    def __init__(self, env, events, directory):
        setup_cpu = time.thread_time_ns()
        self.events = events; self.directory = directory
        self.stop_event = threading.Event(); self.frames = deque(maxlen=48)
        self.transitions = deque(maxlen=12); self.protocols = deque(maxlen=4)
        self.started = time.monotonic_ns(); self.samples = 0; self.cpu_us = 0
        self.max_us = 0; self.max_gap = 0; self.previous = None; self.last_time = None
        self.failed = False; self.baseline = None; self.final = None
        sdk = Path(env.get('ANDROID_HOME', '/nonexistent')).resolve()
        table = sockets()
        qemu = discover({sdk/'emulator/qemu/linux-x86_64/qemu-system-x86_64',
                         sdk/'emulator/qemu/linux-x86_64/qemu-system-x86_64-headless'}, 5554, table)
        adb_path = shutil.which('adb', path=env.get('PATH', ''))
        adb = discover({sdk/'platform-tools/adb', Path(adb_path).resolve() if adb_path else sdk/'unavailable'}, 5037, table)
        self.qemu = Anchor(qemu); self.adb = Anchor(adb)
        # Retain the kernel counter path after process exit; never publish it.
        self.qemu_events = cgroup(qemu['pid']) if qemu else None
        self.shared_cgroup = self.qemu_events == cgroup(os.getpid()) if qemu else None
        self.thread = threading.Thread(target=self.run, daemon=True)
        self.setup_cpu_us = (time.thread_time_ns()-setup_cpu)//1000

    def capture(self):
        table = sockets(); values = dds_observer.summary(self.events)
        ports = [v['port'] for v in values if v['event'] == 'vm_tcp']
        port = ports[-1] if ports else None
        listen = lambda p: -1 if table is None or p is None else int(any(local == p and state == '0A' for local, state, _ in table))
        frame = dict(timeNs=time.monotonic_ns(), qemu=self.qemu.sample(), adbServer=self.adb.sample(),
                     consoleListener=listen(5554), adbListener=listen(5037), vmListener=listen(port),
                     vmEstablished=-1 if table is None or port is None else sum(local == port and state == '01' for local, state, _ in table),
                     ddsCount=len(values), **resources(self.directory, self.qemu.value['pid'] if self.qemu.value else None, self.qemu_events))
        if self.baseline is None: self.baseline = frame
        if self.last_time is not None: self.max_gap = max(self.max_gap, (frame['timeNs']-self.last_time)//1_000_000)
        self.last_time = frame['timeNs']
        transition = {key: frame[key] for key in ('qemu', 'adbServer', 'consoleListener', 'adbListener', 'vmListener')}
        if transition != self.previous:
            self.transitions.append(dict(timeNs=frame['timeNs'], **transition)); self.previous = transition
        protocols = [item for item in values if item['event'] == 'protocol']
        if protocols and len(protocols) > len(self.protocols):
            self.protocols.append(frame | {'protocolCode': protocols[-1].get('code', -1)})
        self.frames.append(frame); self.final = frame; self.samples += 1

    def run(self):
        start_cpu = time.thread_time_ns()
        try:
            while not self.stop_event.is_set() and time.monotonic_ns()-self.started < 490_000_000_000:
                start = time.monotonic_ns(); self.capture()
                self.max_us = max(self.max_us, (time.monotonic_ns()-start)//1000)
                self.stop_event.wait(max(0, .1-(time.monotonic_ns()-start)/1e9))
        except Exception: self.failed = True  # No unfiltered exception/traceback.
        finally:
            self.cpu_us = (time.thread_time_ns()-start_cpu)//1000
            self.qemu.close(); self.adb.close()

    def start(self):
        try: self.thread.start()
        except Exception:
            self.qemu.close(); self.adb.close(); raise

    def stop(self, failed=False):
        if failed: self.stop_event.wait(2)  # Outside the original native deadline.
        self.stop_event.set(); self.thread.join(timeout=2)
        values = dict(result='UNAVAILABLE' if self.failed or self.thread.is_alive() else 'OBSERVED', intervalMs=100,
                      sampleCount=self.samples, elapsedMs=(time.monotonic_ns()-self.started)//1_000_000,
                      maxSampleUs=self.max_us, maxGapMs=self.max_gap, observerCpuUs=self.cpu_us, setupCpuUs=self.setup_cpu_us, sharedCgroup=self.shared_cgroup,
                      baseline=self.baseline, final=self.final, samples=list(self.frames),
                      transitions=list(self.transitions), onProtocol=list(self.protocols),
                      processes={name: (anchor.value | {'pidfd': anchor.had_fd}) if anchor.value else None
                                 for name, anchor in [('qemu', self.qemu), ('adbServer', self.adb)]})
        result = safe(values)
        return result if len(json.dumps(result)) <= 65536 else {'result': 'UNAVAILABLE'}
