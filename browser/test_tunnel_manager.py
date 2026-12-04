"""Offline connector lifecycle tests. The child process only writes fake log lines."""

import asyncio
import os
import subprocess
import sys
import tempfile
import textwrap
import time
import unittest
from pathlib import Path
from unittest.mock import patch

from tunnel_manager import TunnelManager


class TunnelLifecycleTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.runtime = Path(temp.name)
        self.manager = TunnelManager("fake-cloudflared", "http://127.0.0.1:8766", "http2", self.runtime)
        self.addAsyncCleanup(self.manager.close)
        self.public_file = self.runtime / "public-url.txt"

    def simulated_process(self, source):
        child = self.runtime / "mock.py"
        child.write_text("import time, sys\nfrom pathlib import Path\nruntime=Path(__file__).parent\n" +
                         textwrap.dedent(source), encoding="utf-8")
        self.manager._command = lambda: [sys.executable, "-u", str(child)]

    async def until(self, predicate):
        async with asyncio.timeout(8):
            while not predicate():
                await asyncio.sleep(0.015)

    def signal(self, name):
        (self.runtime / name).touch()

    async def test_publishes_only_registered_address_and_withdraws_on_disconnect(self):
        self.public_file.write_text("https://stale.trycloudflare.com", encoding="ascii")
        self.simulated_process("""
            print('error creating quick tunnel https://api.trycloudflare.com/tunnel')
            print('| https://valid-address.trycloudflare.com |')
            (runtime / 'printed').touch()
            while not (runtime / 'register').exists(): time.sleep(.01)
            print('INF Registered tunnel connection connIndex=0 protocol=http2')
            while not (runtime / 'disconnect').exists(): time.sleep(.01)
            print('ERR Connection terminated connIndex=0')
            while not (runtime / 'recover').exists(): time.sleep(.01)
            print('INF Registered tunnel connection connIndex=0 protocol=http2')
            while not (runtime / 'exit').exists(): time.sleep(.01)
        """)
        self.manager.start()
        await self.until(lambda: (self.runtime / "printed").exists())
        self.assertEqual("", self.public_file.read_text())
        self.assertEqual("starting", self.manager.status()["state"])
        self.signal("register")
        await self.until(lambda: self.manager.status()["state"] == "ready")
        self.assertEqual("https://valid-address.trycloudflare.com", self.public_file.read_text().strip())
        self.signal("disconnect")
        await self.until(lambda: self.manager.status()["state"] == "starting")
        self.assertEqual("", self.manager.public_base)
        self.assertEqual("", self.public_file.read_text())
        self.signal("recover")
        await self.until(lambda: self.manager.status()["state"] == "ready")
        self.signal("exit")
        await self.until(lambda: self.manager.status()["state"] == "retrying")
        self.assertEqual("", self.public_file.read_text())
        self.assertGreater(self.manager.status()["retryInSeconds"], 0)

    async def test_rate_limit_survives_restart_and_logs_no_secrets(self):
        self.simulated_process("""
            print('ERR HTTP 429 Too Many Requests Retry-After: 120 Authorization: Bearer test-secret-123')
            sys.exit(1)
        """)
        self.manager.start()
        await self.until(lambda: self.manager.status()["state"] == "retrying")
        self.assertGreaterEqual(self.manager.status()["retryInSeconds"], 119)
        self.assertIn("429", self.manager.status()["message"])
        await self.manager.close()
        self.assertNotIn("test-secret-123", (self.runtime / "tunnel.log").read_text(encoding="utf-8"))
        self.manager.start()
        await self.until(lambda: self.manager.status()["state"] == "retrying")
        self.assertGreaterEqual(self.manager.status()["retryInSeconds"], 118)

    async def test_no_registration_times_out_then_recovers_with_new_process(self):
        self.simulated_process("""
            count = runtime / 'attempts'
            if not count.exists():
                count.touch()
                print('| https://unused.trycloudflare.com |')
                time.sleep(45)
            print('INF Registered tunnel connection')
            print('| https://second-attempt.trycloudflare.com |')
            time.sleep(45)
        """)
        self.manager.startup_timeout = 1
        with patch.object(self.manager, "_retry_delay", return_value=0.02):
            self.manager.start()
            await self.until(lambda: self.manager.status()["state"] == "ready")
            self.assertEqual("https://second-attempt.trycloudflare.com", self.manager.public_base)
            await self.manager.close()
        self.assertEqual("", self.public_file.read_text())
        self.assertEqual("stopped", self.manager.status()["state"])

    async def test_missing_connector_leaves_service_responsive(self):
        self.manager.start()
        await self.until(lambda: self.manager.status()["state"] == "retrying")
        self.assertIn("cloudflared", self.manager.status()["message"])
        self.assertGreaterEqual(self.manager._retry_delay(10, 0), 120)

    @unittest.skipUnless(os.name == "nt", "Windows uses a kill-on-close Job Object")
    async def test_forced_relay_exit_ends_its_child(self):
        # Simulate stop.ps1 Stop-Process by killing a helper that owns a local mock connector.
        connector = self.runtime / "connector.py"
        connector.write_text("import time\ntime.sleep(45)\n")
        owner = self.runtime / "owner.py"
        owner.write_text(textwrap.dedent("""
            import ctypes, subprocess, sys, time
            from pathlib import Path
            sys.path.insert(0, sys.argv[1])
            from tunnel_manager import _child_job
            root = Path(__file__).parent
            child = subprocess.Popen([sys.executable, str(root/'connector.py')])
            try:
                handle = _child_job(child.pid)
                (root/'child.pid').write_text(str(child.pid))
                time.sleep(45)
            finally:
                child.kill()
        """), encoding="utf-8")
        proc = subprocess.Popen(
            [sys.executable, str(owner), str(Path(__file__).parent)], creationflags=subprocess.CREATE_NO_WINDOW,
        )
        self.addCleanup(proc.wait, 5)
        self.addCleanup(proc.kill)
        path = self.runtime / "child.pid"
        await self.until(path.exists)
        import ctypes
        from ctypes import wintypes as wt
        kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel.OpenProcess.argtypes, kernel.OpenProcess.restype = [wt.DWORD, wt.BOOL, wt.DWORD], wt.HANDLE
        kernel.WaitForSingleObject.argtypes = [wt.HANDLE, wt.DWORD]
        kernel.CloseHandle.argtypes = [wt.HANDLE]
        child_handle = kernel.OpenProcess(0x100000, False, int(path.read_text()))
        self.assertTrue(child_handle)
        self.addCleanup(kernel.CloseHandle, child_handle)
        proc.kill()
        self.assertEqual(0, await asyncio.to_thread(kernel.WaitForSingleObject, child_handle, 3000))


if __name__ == "__main__":
    unittest.main()
