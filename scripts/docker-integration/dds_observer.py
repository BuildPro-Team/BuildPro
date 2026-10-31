"""Diagnostic only: private SDK copy, byte-preserving DDS stderr observation.

Never records argv, environment, raw protocol/exception text or URI paths.
The SDK's launcher, DDS implementation and native assertions remain unchanged.
An extra owned parent observes the DDS child's actual exit; timing can differ.
"""
import errno
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import socket
import stat
import subprocess
import sys
import threading
import time


EVENTS = {'spawn', 'spawn_error', 'protocol', 'stderr_eof', 'signal', 'exit', 'vm_tcp', 'adb_state', 'adb_boot', 'adb_api', 'adb_forward', 'lifetime'}
CATEGORIES = {'started', 'structured_error', 'unexpected_shape', 'utf8_error', 'json_error', 'empty_stream',
              'oversized', 'connected', 'refused', 'timeout', 'unavailable', 'device', 'offline', 'missing',
              'transport_error', 'ready', 'unexpected', 'present', 'absent', 'ENOENT', 'EACCES', 'EADDRINUSE',
              'ECONNREFUSED', 'ECONNRESET', 'EPIPE', 'EIO', 'OTHER', 'alive', 'zombie', 'not_present', 'identity_changed'}
NUMBERS = {'timeNs', 'pid', 'childPid', 'ppid', 'pgrp', 'sid', 'startTicks', 'code', 'errno', 'port', 'wrapperPid'}


def safe_event(value):
    if not isinstance(value, dict) or not isinstance(value.get('event'), str) or value['event'] not in EVENTS:
        raise ValueError('Unknown diagnostic event.')
    result = {'event': value['event']}
    for key, item in value.items():
        if key == 'event': continue
        if key == 'category' and isinstance(item, str) and item in CATEGORIES: result[key] = item
        elif key == 'phase' and isinstance(item, str) and item in {'launch', 'protocol', 'after_command'}: result[key] = item
        elif key in NUMBERS and type(item) is int and -255 <= item <= 2**63 - 1: result[key] = item
        elif key == 'ownedChild' and type(item) is bool: result[key] = item
        elif key == 'processState' and isinstance(item, str) and item in {'running', 'sleeping', 'zombie', 'dead', 'other'}: result[key] = item
        else: raise ValueError('Unapproved diagnostic value.')
    return result


def private_file(path):
    path = Path(path)
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_uid != os.getuid() or info.st_mode & 0o077:
        raise ValueError('Unsafe diagnostic file.')
    parent = path.parent.lstat()
    if not stat.S_ISDIR(parent.st_mode) or parent.st_uid != os.getuid() or parent.st_mode & 0o077:
        raise ValueError('Unsafe diagnostic parent.')
    return path


def append(path, **value):
    # Best-effort observation must not change the original DDS outcome.
    try:
        item = safe_event(value | {'timeNs': time.monotonic_ns()})
        fd = os.open(private_file(path), os.O_WRONLY | os.O_APPEND | os.O_NOFOLLOW)
        try: os.write(fd, (json.dumps(item, separators=(',', ':'))+'\n').encode())
        finally: os.close(fd)
    except (OSError, ValueError): pass


def identity(pid):
    try:
        text = Path('/proc', str(pid), 'stat').read_text().rsplit(') ', 1)[1].split()
        return {'pid': pid, 'ppid': int(text[1]), 'pgrp': int(text[2]), 'sid': int(text[3]), 'startTicks': int(text[19]),
                'processState': {'R': 'running', 'S': 'sleeping', 'Z': 'zombie', 'X': 'dead'}.get(text[0], 'other')}
    except (OSError, ValueError, IndexError): return {}


def os_category(number):
    return {errno.ENOENT: 'ENOENT', errno.EACCES: 'EACCES', errno.EADDRINUSE: 'EADDRINUSE',
            errno.ECONNREFUSED: 'ECONNREFUSED', errno.ECONNRESET: 'ECONNRESET', errno.EPIPE: 'EPIPE', errno.EIO: 'EIO'}.get(number, 'OTHER')


def protocol(data, final=False):
    if len(data) > 65536: return {'category': 'oversized'}
    try: decoded = data.decode('utf-8')
    except UnicodeDecodeError: return {'category': 'utf8_error'} if final else None
    try: result = json.loads(decoded)
    except json.JSONDecodeError:
        return {'category': 'empty_stream' if not data else 'json_error'} if final else None
    if not isinstance(result, dict): return {'category': 'unexpected_shape'}
    if result.get('state') == 'started': return {'category': 'started'}
    if result.get('state') != 'error': return {'category': 'unexpected_shape'}
    value = {'category': 'structured_error'}
    details = result.get('ddsExceptionDetails')
    if isinstance(details, dict):
        code = details.get('error_code')
        if type(code) is int and 0 <= code <= 32: value['code'] = code
    # Never retain serialized error text, stack, protocol or authentication URI.
    error = result.get('error')
    if isinstance(error, str):
        match = re.search(r'\berrno\s*=\s*([0-9]{1,3})\b', error)
        if match: value['errno'] = int(match[1])
    return value


def transport(path, port, phase='launch'):
    if port:
        try:
            with socket.create_connection(('127.0.0.1', port), timeout=.4): pass
            category = 'connected'
        except ConnectionRefusedError: category = 'refused'
        except TimeoutError: category = 'timeout'
        except OSError: category = 'unavailable'
        append(path, event='vm_tcp', category=category, port=port, phase=phase)
    probes = [('adb_state', ['get-state']), ('adb_boot', ['shell', 'getprop', 'sys.boot_completed']),
              ('adb_api', ['shell', 'getprop', 'ro.build.version.sdk']), ('adb_forward', ['forward', '--list'])]
    for event, args in probes:
        try:
            result = subprocess.run(['adb', '-s', 'emulator-5554', *args], capture_output=True, timeout=1.5)
            text = result.stdout.decode('utf-8', errors='replace').strip()
            category = 'unexpected'
            if event == 'adb_state' and result.returncode == 0 and text == 'device': category = 'device'
            elif event == 'adb_boot' and result.returncode == 0 and text == '1': category = 'ready'
            elif event == 'adb_api' and result.returncode == 0 and text == '35': category = 'ready'
            elif event == 'adb_forward' and result.returncode == 0:
                category = 'present' if port and any(re.fullmatch(rb'[^\s]+ tcp:'+str(port).encode()+rb' tcp:[0-9]+', line.strip()) for line in result.stdout.splitlines()) else 'absent'
            elif result.returncode:
                error = result.stderr.lower()
                category = 'offline' if b'offline' in error else 'missing' if b'not found' in error or b'no devices' in error else 'transport_error'
            append(path, event=event, code=result.returncode, category=category, phase=phase)
        except subprocess.TimeoutExpired: append(path, event=event, category='timeout', phase=phase)
        except OSError: append(path, event=event, category='unavailable', phase=phase)


def run_dds(real, args, path, write=None):
    private_file(path)
    port = 0
    for arg in args:
        match = re.match(r'^--vm-service-uri=https?://(?:127\.0\.0\.1|localhost):([0-9]{1,5})/', arg)
        if match and 0 < int(match[1]) < 65536: port = int(match[1])
    child = None; observed = {}; pending_signals = []
    def forward_signal(number, _frame):
        # Flutter holds the wrapper PID. Preserve its shutdown/cancellation target
        # using only this unreaped direct child and its verified birth identity.
        if child is None or not observed:
            pending_signals.append(number)
            return
        now = identity(child.pid)
        if (observed.get('startTicks') is not None and now.get('startTicks') == observed['startTicks']
                and now.get('ppid') == os.getpid() and child.poll() is None):
            try:
                child.send_signal(number)
                append(path, event='signal', childPid=child.pid, code=number, ownedChild=True)
            except ProcessLookupError: pass
    previous = {number: signal.signal(number, forward_signal) for number in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP)}
    try:
        child = subprocess.Popen([str(real), *args], stderr=subprocess.PIPE)
    except OSError as error:
        for number, handler in previous.items(): signal.signal(number, handler)
        append(path, event='spawn_error', category=os_category(error.errno), errno=error.errno or 0)
        return 127
    observed = identity(child.pid)
    append(path, event='spawn', wrapperPid=os.getpid(), childPid=child.pid,
           ownedChild=observed.get('ppid') == os.getpid(), **observed)
    for number in pending_signals[:]: forward_signal(number, None)
    observer = threading.Thread(target=transport, args=(path, port), daemon=True); observer.start()
    bounded = bytearray(); classified = False; forwarding = True
    try:
        while True:
            chunk = os.read(child.stderr.fileno(), 4096)
            if not chunk: break
            if forwarding:
                try:
                    if write: write(chunk)
                    else:
                        pending = memoryview(chunk)
                        while pending: pending = pending[os.write(2, pending):]
                except BrokenPipeError: forwarding = False
            if not classified:
                bounded.extend(chunk[:65537-len(bounded)])
                value = protocol(bytes(bounded))
                if value:
                    append(path, event='protocol', **value); classified = True; bounded.clear()
                    if value['category'] != 'started': threading.Thread(target=transport, args=(path, port, 'protocol'), daemon=True).start()
        if not classified: append(path, event='protocol', **protocol(bytes(bounded), final=True))
        # DDS closes its startup stream while continuing to serve. Dart's
        # json.decoder emits only after EOF, so relay that boundary *before*
        # waiting for the long-running service. Keep stdout and PID alive:
        # the launcher uses stdout EOF for done and this PID for shutdown.
        if write is None: os.close(2)
        append(path, event='stderr_eof', childPid=child.pid)
        code = child.wait()
        append(path, event='exit', childPid=child.pid, code=code)
        observer.join(timeout=.1)
        return code
    finally:
        child.stderr.close()
        for number, handler in previous.items(): signal.signal(number, handler)


def exit_like_child(code):
    # sys.exit(-SIGTERM) would become status241 instead of a SIGTERM death.
    if code < 0:
        signal.signal(-code, signal.SIG_DFL)
        os.kill(os.getpid(), -code)
    sys.exit(code)


def install(env, private_root):
    # Follow symlinks into independent bytes; never hard-link or edit original SDK.
    info = Path(private_root).lstat()
    if not stat.S_ISDIR(info.st_mode) or info.st_uid != os.getuid() or info.st_mode & 0o077:
        raise ValueError('SDK copy requires the owned private diagnostic directory.')
    original = Path(env['FLUTTER_ROOT']).resolve()
    version = json.loads((original/'bin/cache/flutter.version.json').read_text())
    if version['frameworkVersion'] != '3.47.7' or not version['dartSdkVersion'].startswith('3.13.5'):
        raise ValueError('Pinned diagnostic SDK required.')
    target = Path(private_root)/'observed-flutter'
    shutil.copytree(original, target, symlinks=False)
    if shutil.disk_usage(private_root).free < 9_000_000_000:
        raise ValueError('Diagnostic SDK copy leaves insufficient measured native build space.')
    dart = target/'bin/cache/dart-sdk/bin/dart'
    digest = hashlib.sha256(dart.read_bytes()).hexdigest()
    # Keep the real CLI's original filename/root: DartDev locates sibling tools.
    # Only the copy receives a dispatcher; the original installation is read-only.
    real = original/'bin/cache/dart-sdk/bin/dart'
    if digest != hashlib.sha256(real.read_bytes()).hexdigest(): raise ValueError('SDK binary copy changed.')
    module = Path(__file__).resolve()
    dart.write_text('#!/usr/bin/env python3\nimport os,sys\nfrom pathlib import Path\nsys.path.insert(0,'+repr(str(module.parent))+')\nimport dds_observer\nreal=Path('+repr(str(real))+')\nif len(sys.argv)>1 and sys.argv[1]=="development-service" and os.environ.get("BUILDPRO_DDS_EVENTS"):\n dds_observer.exit_like_child(dds_observer.run_dds(real,sys.argv[1:],Path(os.environ["BUILDPRO_DDS_EVENTS"])))\nos.execv(str(real),[str(real),*sys.argv[1:]])\n')
    dart.chmod(0o755)
    if digest != hashlib.sha256(real.read_bytes()).hexdigest(): raise ValueError('SDK binary copy changed.')
    return env | {'FLUTTER_ROOT': str(target), 'PATH': str(target/'bin')+os.pathsep+env['PATH']}, digest


def summary(path):
    raw = private_file(path).read_bytes()
    if len(raw) > 65536: raise ValueError('Diagnostic event budget exceeded.')
    return [safe_event(json.loads(line)) for line in raw.splitlines()]


def observe_lifetime(path):
    for event in summary(path):
        if event['event'] != 'spawn' or not event.get('ownedChild') or 'startTicks' not in event: continue
        now = identity(event['childPid'])
        category = 'not_present' if not now else 'identity_changed' if now['startTicks'] != event['startTicks'] else 'zombie' if now['processState'] == 'zombie' else 'alive'
        append(path, event='lifetime', childPid=event['childPid'], category=category, phase='after_command')
