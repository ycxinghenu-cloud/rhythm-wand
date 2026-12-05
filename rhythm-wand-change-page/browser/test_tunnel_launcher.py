"""Windows launcher smoke test using disposable services and ports, never a public tunnel."""
import concurrent.futures
import http.client
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import unittest

BROWSER = Path(__file__).resolve().parent

# A small loopback relay records the configuration it inherited and accepts the real stop request.
RELAY = """
import json, os, threading
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
runtime = Path(__file__).parent / 'runtime'
key = 'fixture-' + str(os.getpid())
(runtime / 'relay-stop.key').write_text(key)
info = {'relayPid': os.getpid(), 'lanAddress': os.environ['WAND_LAN_IP'],
        'tunnel': {'mode': os.environ['WAND_TUNNEL_MODE'],
                   'protocol': os.environ['WAND_TUNNEL_PROTOCOL'], 'baseUrl': os.getenv('WAND_PAIRING_URL', ''), 'state': 'retrying'}}
class Handler(BaseHTTPRequestHandler):
    def do_HEAD(self):
        missing = (runtime / ('old-' + str(os.getpid()))).exists()
        self.send_response(404 if self.path == '/history' and missing else 200)
        self.end_headers()
    def do_GET(self):
        self.send_response(200)
        self.send_header('Content-Type', 'application/json')
        self.end_headers()
        if self.path == '/battle/status':
            body = {'running': (runtime / 'in-game').exists(), 'desktopReturn': not (runtime / 'old-menu').exists()}
        else:
            body = dict(info, players={'P1': {'rtc': {'dataChannel': 'open' if (runtime / 'paired').exists() else 'closed'}}})
        self.wfile.write(json.dumps(body).encode())
    def do_POST(self):
        if self.path != '/runtime/stop' or self.headers.get('X-Wand-Stop-Key') != key:
            self.send_error(403)
            return
        (runtime / ('graceful-' + str(os.getpid()))).touch()
        self.send_response(200)
        self.end_headers()
        threading.Thread(target=self.server.shutdown).start()
HTTPServer(('127.0.0.1', int(os.environ['WAND_HTTP_PORT'])), Handler).serve_forever()
"""

# Isolate Windows network-adapter enumeration, which can require privileges on test machines.
NETWORK = """
function Get-WandLanAddress { [pscustomobject]@{Address='127.0.0.1'; Interface='loopback'} }
function Get-WandPython { $env:WAND_PYTHON }
function Get-NetUDPEndpoint { }
function Get-NetTCPConnection {
    try {
        $info = Invoke-RestMethod 'http://127.0.0.1:8766/info' -TimeoutSec 1
        [pscustomobject]@{OwningProcess=$info.relayPid}
    } catch { }
}
"""


def free_port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]


@unittest.skipUnless(os.name == 'nt', 'Windows PowerShell launcher')
class LauncherTests(unittest.TestCase):
    def test_reopen_reconfigure_and_stop(self):
        port = free_port()
        with tempfile.TemporaryDirectory(prefix='Wand launcher test ') as directory:
            folder = Path(directory) / 'browser'
            folder.mkdir()
            (folder / 'relay.py').write_text(RELAY, encoding='utf-8')
            for name in ('start.ps1', 'network.ps1', 'stop.ps1'):
                source = (BROWSER / name).read_text(encoding='utf-8-sig')
                if name == 'network.ps1':
                    source += NETWORK
                source = source.replace('8766', str(port)).replace('import aiohttp, aiortc, aioice, qrcode, PIL', 'pass')
                (folder / name).write_text(source, encoding='utf-8-sig')
            env = dict(os.environ, WAND_PYTHON=sys.executable, WAND_CLOUDFLARED=str(folder / 'missing-tool.exe'))
            runtime = folder / 'runtime'

            def run(script, *args):
                with tempfile.TemporaryFile() as output:
                    result = subprocess.run(
                        ['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
                         str(folder / script), *args], env=env, stdout=output, stderr=output, timeout=65)
                    if result.returncode:
                        relay_log = runtime / 'relay-error.log'
                        details = relay_log.read_text(errors='replace') if relay_log.exists() else ''
                        output.seek(0)
                        self.fail(output.read().decode(errors='replace') + details)

            def start(*args):
                run('start.ps1', '-NoLaunch', '-NoBrowser', *args)

            def info():
                conn = http.client.HTTPConnection('127.0.0.1', port, timeout=3)
                try:
                    conn.request('GET', '/info')
                    return json.loads(conn.getresponse().read())
                finally:
                    conn.close()

            try:
                # Simultaneous double-clicks while the external link is unavailable.
                with concurrent.futures.ThreadPoolExecutor(2) as pool:
                    launches = [pool.submit(start) for _ in range(2)]
                    for launch in launches:
                        launch.result()
                first = info()
                self.assertEqual(first['tunnel']['mode'], 'hosted')
                self.assertEqual(first['tunnel']['baseUrl'], 'https://play.rhythmwand.dev')
                self.assertEqual(first['tunnel']['state'], 'retrying')
                self.assertFalse(list(runtime.glob('graceful-*')))
                start()
                self.assertEqual(info()['relayPid'], first['relayPid'])

                # A live round keeps its relay. At the next idle launch an obsolete relay is replaced.
                (runtime / ('old-' + str(first['relayPid']))).touch()
                (runtime / 'in-game').touch()
                start()
                self.assertEqual(info()['relayPid'], first['relayPid'])
                (runtime / 'in-game').unlink()
                start()
                upgraded = info()
                self.assertNotEqual(upgraded['relayPid'], first['relayPid'])
                self.assertTrue((runtime / ('graceful-' + str(first['relayPid']))).exists())
                first = upgraded
                start()
                self.assertEqual(info()['relayPid'], first['relayPid'])

                # Keep a paired phone on the old desktop service until the user ends that session.
                (runtime / 'old-menu').touch()
                (runtime / 'paired').touch()
                start()
                self.assertEqual(info()['relayPid'], first['relayPid'])
                (runtime / 'paired').unlink()
                start()
                self.assertNotEqual(info()['relayPid'], first['relayPid'])
                (runtime / 'old-menu').unlink()
                first = info()

                # A copied runtime record must not authorize stopping the original project.
                other = folder.parent / 'copy' / 'browser'
                (other / 'runtime').mkdir(parents=True)
                for name in ('network.ps1', 'stop.ps1', 'runtime/processes.json', 'runtime/relay-stop.key'):
                    (other / name).write_bytes((folder / name).read_bytes())
                run(other / 'stop.ps1')
                self.assertEqual(info()['relayPid'], first['relayPid'])

                start('-QuickTunnel', '-TunnelProtocol', 'quic')
                second = info()
                self.assertEqual(second['tunnel']['mode'], 'quick')
                self.assertTrue((runtime / ('graceful-' + str(first['relayPid']))).exists())
                self.assertEqual(second['tunnel']['protocol'], 'quic')
                start('-NoTunnel')
                third = info()
                self.assertEqual(third['tunnel']['mode'], 'off')
                self.assertTrue((runtime / ('graceful-' + str(second['relayPid']))).exists())
                run('stop.ps1')
                self.assertTrue((runtime / ('graceful-' + str(third['relayPid']))).exists())
                self.assertFalse((runtime / 'processes.json').exists())
                with self.assertRaises(OSError):
                    info()
            finally:
                run('stop.ps1')


if __name__ == '__main__':
    unittest.main()
