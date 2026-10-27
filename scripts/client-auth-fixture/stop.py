"""Best-effort stop of this CI job's verified disposable HTTPS API only."""
import os
from pathlib import Path
import signal
import time


def main():
    if os.environ.get('GITHUB_ACTIONS') != 'true':
        raise SystemExit('Cleanup is restricted to the isolated CI fixture.')
    root = Path(os.environ['RUNNER_TEMP']) / 'buildpro-clients18'
    pidfile = root / 'backend.pid'
    if not pidfile.exists():
        print('Fixture cleanup: no API process was started.')
        return
    assert root.stat().st_uid == os.getuid() and root.stat().st_mode & 0o077 == 0
    assert pidfile.stat().st_uid == os.getuid()
    pid = int(pidfile.read_text())
    expected = str(Path(__file__).resolve().parents[2] / 'backend/src/BuildPro.Api/bin/Release/net10.0/BuildPro.Api.dll').encode()

    def owned_api():
        process = Path('/proc') / str(pid)
        try:
            args = (process / 'cmdline').read_bytes().split(b'\0')
            return process.stat().st_uid == os.getuid() and len(args) > 1 and args[1] == expected
        except FileNotFoundError:
            return False

    if not owned_api():
        print('Fixture cleanup: API exited or PID no longer identifies the owned fixture; no signal sent.')
        return
    try:
        os.kill(pid, signal.SIGTERM)
    except ProcessLookupError:
        return
    for _ in range(20):
        if not owned_api():
            print('Fixture cleanup: disposable API stopped.')
            return
        time.sleep(.25)
    if owned_api():
        try:
            os.kill(pid, signal.SIGKILL)
        except ProcessLookupError:
            return
        print('Fixture cleanup: stopped unresponsive disposable API.')


if __name__ == '__main__':
    main()
