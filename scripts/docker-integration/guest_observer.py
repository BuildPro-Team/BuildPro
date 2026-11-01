"""Bounded guest evidence over an existing owned adb server; never reset it.

No subprocess, process signals, cmdline/environment/VM URI/device log reads.
Private boot UUID is compared in memory only; public values are fixed enums
and numbers. A failed request yields UNKNOWN identities, never inferred death.
"""
from collections import deque
import json
import os
from pathlib import Path
import re
import shlex
import socket
import threading
import time

import dds_observer
import transport_observer


def integer(value):
    if not re.fullmatch(r'-?[0-9]{1,18}', value): raise ValueError('Invalid numeric observation.')
    result = int(value)
    if not -1 <= result < 2**63: raise ValueError('Invalid numeric observation.')
    return result


def identity(value):
    parts = value.split(',')
    if len(parts) != 3 or parts[2] not in {'R','S','D','T','t','Z','X','I','?'}: raise ValueError('Invalid process observation.')
    pid, birth = map(integer, parts[:2])
    return dict(pid=pid, startTicks=birth, state={'R':'RUNNING','S':'SLEEPING','D':'IO_WAIT','T':'STOPPED',
                't':'STOPPED','Z':'ZOMBIE','X':'ZOMBIE','I':'SLEEPING','?':'UNKNOWN'}[parts[2]])


def parse_frame(raw):
    if len(raw) > 2048: raise ValueError('Frame budget exceeded.')
    fields = raw.decode('ascii').strip().split('|')
    if len(fields) != 14 or fields[0] != 'G1': raise ValueError('Invalid guest frame.')
    boot = fields[1]
    if boot != '-' and not re.fullmatch(r'[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}', boot): raise ValueError('Invalid boot observation.')
    up = fields[2]
    if up == '-': uptime = -1
    elif re.fullmatch(r'[0-9]{1,12}\.[0-9]{1,3}',up):
        seconds, fraction = up.split('.'); uptime=int(seconds)*1000+int(fraction.ljust(3,'0'))
    else: raise ValueError('Invalid uptime observation.')
    return dict(_boot=boot, uptimeMs=uptime, adbd=identity(fields[3]), systemServer=identity(fields[4]),
                appUid=integer(fields[5]), app=identity(fields[6]), memAvailableKB=integer(fields[7]),
                swapFreeKB=integer(fields[8]), oomKills=integer(fields[9]), helper=identity(fields[10]),
                helperCpuTicks=integer(fields[11]), helperRssKB=integer(fields[12]), clockTicksHz=integer(fields[13]))


def script(proc='/proc', app_uid=None):
    source = Path(__file__).with_name('guest_probe.sh').read_text()
    uid = ('package=$(cmd package list packages -U "$PKG" 2>/dev/null)\n'
           'case "$package" in "package:$PKG uid:"*) app_uid=${package##*uid:} ;; esac')
    if app_uid is not None: uid='app_uid='+str(integer(str(app_uid)))
    return source.replace('@PROC@',shlex.quote(str(proc))).replace('@UID@',uid)


class Model:
    def __init__(self):
        self.boot=None; self.previous_up=-1; self.births={}; self.boot_changes=0
        self.offline=0; self.recoveries=0; self.last_transport=None
        self.frames=deque(maxlen=48); self.transitions=deque(maxlen=12)
        self.last_key=None; self.first=None; self.count=0

    def add(self, private=None, transport='READY'):
        frame=dict(timeNs=time.monotonic_ns(),transport=transport,boot='UNKNOWN',uptimeRelation='UNKNOWN')
        if private is not None:
            value=dict(private); boot=value.pop('_boot'); valid_boot=boot!='-'
            same=valid_boot and self.boot==boot
            frame['boot']='SAME' if same else 'FIRST' if valid_boot and self.boot is None else 'CHANGED' if valid_boot else 'UNKNOWN'
            if frame['boot']=='CHANGED': self.boot_changes+=1; self.births.clear()
            up=value['uptimeMs']
            if up>=0 and self.previous_up>=0: frame['uptimeRelation']='DECREASED' if up<self.previous_up else 'ADVANCED'
            for role in ('adbd','systemServer','app'):
                item=value[role]; valid=item['pid']>0 and item['startTicks']>0
                previous=self.births.get(role)
                item=dict(item,change='SAME' if same and valid and previous==(item['pid'],item['startTicks']) else
                          'CHANGED' if same and valid and previous else 'FIRST' if same and valid else 'UNKNOWN')
                value[role]=item
                if valid and valid_boot: self.births[role]=(item['pid'],item['startTicks'])
            if valid_boot:self.boot=boot
            if up>=0:self.previous_up=up
            frame.update(value)
        if transport!='READY':self.offline+=1
        if transport=='READY' and self.last_transport is not None and self.last_transport!='READY':self.recoveries+=1
        self.last_transport=transport
        key=(transport,frame['boot'],frame['uptimeRelation'],*(tuple(frame.get(role,{}).get(k) for k in ('pid','startTicks','change')) for role in ('adbd','systemServer','app')))
        if key!=self.last_key:
            self.transitions.append(frame);self.last_key=key
        self.frames.append(frame);self.count+=1
        if self.first is None and private is not None:self.first=frame


KEYS=set('result stopReason sampleCount elapsedMs connectionAttempts hostCpuUs hostRssBeforeKB hostRssAfterKB maxRequestUs maxGapMs first frames transitions bootChanges nonReadyObservations recoveries timeNs transport boot uptimeRelation uptimeMs adbd systemServer app appUid helper pid startTicks state change memAvailableKB swapFreeKB oomKills helperCpuTicks helperRssKB clockTicksHz'.split())
ENUMS={'OBSERVED','UNKNOWN','NORMAL','BUDGET','DURATION','ERROR','READY','OFFLINE','MISSING','SERVER_UNAVAILABLE','TIMEOUT','INVALID','FIRST','SAME','CHANGED','DECREASED','ADVANCED','RUNNING','SLEEPING','IO_WAIT','STOPPED','ZOMBIE'}


def safe(value):
    if type(value) is int and -1 <= value < 2**63:return value
    if value is None:return value
    if isinstance(value,str) and value in ENUMS:return value
    if isinstance(value,list) and len(value)<=48:return [safe(v) for v in value]
    if isinstance(value,dict) and set(value)<=KEYS:return {k:safe(v) for k,v in value.items()}
    raise ValueError('Unapproved guest diagnostic value.')


class Unavailable(Exception):
    def __init__(self,category): self.category=category


def exact(stream,count):
    data=bytearray()
    while len(data)<count:
        chunk=stream.recv(count-len(data))
        if not chunk:raise Unavailable('MISSING')
        data.extend(chunk)
    return bytes(data)


def request(stream,command):
    payload=command.encode()
    if len(payload)>65535:raise Unavailable('INVALID')
    stream.sendall(f'{len(payload):04x}'.encode()+payload)
    status=exact(stream,4)
    if status==b'OKAY':return
    if status!=b'FAIL':raise Unavailable('INVALID')
    try:length=int(exact(stream,4),16)
    except ValueError:raise Unavailable('INVALID')
    if length>1024:raise Unavailable('INVALID')
    error=exact(stream,length).lower()
    raise Unavailable('OFFLINE' if b'offline' in error else 'MISSING')


class Client:
    def __init__(self,guard):self.guard=guard;self.stream=None;self.requests=0
    def open(self):
        if not self.guard():raise Unavailable('SERVER_UNAVAILABLE')
        stream=socket.create_connection(('127.0.0.1',5037),timeout=.5)
        self.stream=stream;self.requests=0;stream.settimeout(2)
        try:
            request(stream,'host:transport:emulator-5554')
            request(stream,'shell:sh -c '+shlex.quote(script()))
        except Exception:self.close();raise
    def sample(self):
        stream=self.stream
        if stream is None:raise Unavailable('MISSING')
        if self.requests>=500:raise Unavailable('BUDGET')
        self.requests+=1
        stream.sendall(b'S\n');data=bytearray()
        while len(data)<=2048:
            chunk=stream.recv(1)
            if not chunk:raise Unavailable('MISSING')
            if chunk==b'\n':return parse_frame(bytes(data))
            data.extend(chunk)
        raise Unavailable('INVALID')
    def close(self):
        if self.stream:
            try:self.stream.shutdown(socket.SHUT_RDWR)
            except OSError:pass
            self.stream.close();self.stream=None


class Monitor:
    def __init__(self,host,events):
        self.host=host;self.events=events;self.stop_event=threading.Event();self.model=Model()
        self.client=Client(self.guard);self.connections=0;self.failed=False;self.reason='NORMAL'
        self.started=time.monotonic_ns();self.cpu_us=0;self.max_request=0;self.max_gap=0;self.last_frame=None
        self.rss_before=transport_observer.counters('/proc/self/status',('VmRSS',))['VmRSS']
        self.thread=threading.Thread(target=self.run,daemon=True)
    def guard(self):
        return bool(self.host.qemu.value and self.host.adb.value and self.host.qemu.sample()['state']=='alive' and self.host.adb.sample()['state']=='alive')
    def run(self):
        cpu=time.thread_time_ns();next_sample=0;fast_until=0;seen=0
        try:
            while not self.stop_event.is_set() and time.monotonic_ns()-self.started<500_000_000_000:
                now=time.monotonic();values=dds_observer.summary(self.events)
                count=sum(v['event'] in {'spawn','protocol'} for v in values)
                if count>seen:fast_until=now+4;next_sample=min(next_sample,now);seen=count
                if now<next_sample:self.stop_event.wait(min(.1,next_sample-now));continue
                start=time.monotonic_ns()
                try:
                    if not self.client.stream:
                        if self.connections>=8:self.reason='BUDGET';break
                        self.connections+=1;self.client.open()
                    frame=self.client.sample();self.model.add(frame)
                except Unavailable as error:
                    if self.stop_event.is_set():break
                    if error.category=='BUDGET':self.reason='BUDGET';break
                    self.model.add(transport=error.category);self.client.close()
                except TimeoutError:
                    if self.stop_event.is_set():break
                    self.model.add(transport='TIMEOUT');self.client.close()
                except (OSError,ValueError,UnicodeError):
                    if self.stop_event.is_set():break
                    self.model.add(transport='INVALID');self.client.close()
                stamp=time.monotonic_ns()
                self.max_request=max(self.max_request,(stamp-start)//1000)
                if self.last_frame:self.max_gap=max(self.max_gap,(stamp-self.last_frame)//1_000_000)
                self.last_frame=stamp
                next_sample=time.monotonic()+(.25 if self.client.stream and time.monotonic()<fast_until else 1)
            if not self.stop_event.is_set() and self.reason=='NORMAL':self.reason='DURATION'
        except Exception:self.failed=True;self.reason='ERROR'
        finally:self.client.close();self.cpu_us=(time.thread_time_ns()-cpu)//1000
    def start(self):self.thread.start()
    def stop(self,failed=False):
        if failed:self.stop_event.wait(4)
        self.stop_event.set();self.client.close();self.thread.join(timeout=3)
        value=dict(result='OBSERVED' if self.model.first and not self.failed and not self.thread.is_alive() and self.reason=='NORMAL' else 'UNKNOWN',
                   stopReason=self.reason,sampleCount=self.model.count,elapsedMs=(time.monotonic_ns()-self.started)//1_000_000,connectionAttempts=self.connections,
                   hostCpuUs=self.cpu_us,hostRssBeforeKB=self.rss_before,hostRssAfterKB=transport_observer.counters('/proc/self/status',('VmRSS',))['VmRSS'],
                   maxRequestUs=self.max_request,maxGapMs=self.max_gap,first=self.model.first,frames=list(self.model.frames),transitions=list(self.model.transitions),
                   bootChanges=self.model.boot_changes,nonReadyObservations=self.model.offline,recoveries=self.model.recoveries)
        result=safe(value)
        return result if len(json.dumps(result))<=49152 else {'result':'UNKNOWN'}
