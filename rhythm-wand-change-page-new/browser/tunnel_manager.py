"""Keep the optional HTTPS pairing endpoint alive independently of the local relay."""

import asyncio
import ctypes
import logging
import math
import os
import random
import re
import subprocess
import tempfile
import time
from contextlib import suppress
from logging.handlers import RotatingFileHandler
from pathlib import Path


_URL = re.compile(r"\|\s*(https://(?!api\.)(?!-)[a-z0-9-]{1,63}(?<!-)\.trycloudflare\.com)\s*\|", re.I)
_REGISTERED = "registered tunnel connection"
_DISCONNECTED = ("connection terminated", "retrying connection in up to", "unregistered tunnel connection")
_RATE_LIMIT = re.compile(r"\b429\b|too many requests|rate limit", re.I)
_RETRY_AFTER = re.compile(r"\bretry-after[\s\"':=]+(\d{1,9})\b", re.I)


def _child_job(pid):
    """Keep a Windows tunnel from outliving a force-stopped relay."""
    if os.name != "nt":
        return None
    from ctypes import wintypes as wt

    class BasicLimits(ctypes.Structure):
        _fields_ = [
            ("process_time", ctypes.c_int64), ("job_time", ctypes.c_int64),
            ("flags", wt.DWORD), ("min_ws", ctypes.c_size_t), ("max_ws", ctypes.c_size_t),
            ("max_processes", wt.DWORD), ("affinity", ctypes.c_size_t),
            ("priority", wt.DWORD), ("scheduling", wt.DWORD),
        ]

    class ExtendedLimits(ctypes.Structure):
        _fields_ = [
            ("basic", BasicLimits), ("io_counters", ctypes.c_uint64 * 6),
            ("memory_limits", ctypes.c_size_t * 4),
        ]

    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    for function, arguments, result in (
        (kernel.CreateJobObjectW, [wt.LPVOID, wt.LPCWSTR], wt.HANDLE),
        (kernel.SetInformationJobObject, [wt.HANDLE, ctypes.c_int, wt.LPVOID, wt.DWORD], wt.BOOL),
        (kernel.OpenProcess, [wt.DWORD, wt.BOOL, wt.DWORD], wt.HANDLE),
        (kernel.AssignProcessToJobObject, [wt.HANDLE, wt.HANDLE], wt.BOOL),
        (kernel.CloseHandle, [wt.HANDLE], wt.BOOL),
    ):
        function.argtypes, function.restype = arguments, result

    job = kernel.CreateJobObjectW(None, None)
    if not job:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        limits = ExtendedLimits()
        limits.basic.flags = 0x2000  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if not kernel.SetInformationJobObject(job, 9, ctypes.byref(limits), ctypes.sizeof(limits)):
            raise ctypes.WinError(ctypes.get_last_error())
        child = kernel.OpenProcess(0x0101, False, pid)  # SET_QUOTA | TERMINATE
        if not child:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            if not kernel.AssignProcessToJobObject(job, child):
                raise ctypes.WinError(ctypes.get_last_error())
        finally:
            kernel.CloseHandle(child)
        return lambda: kernel.CloseHandle(job)
    except BaseException:
        kernel.CloseHandle(job)
        raise


class TunnelManager:
    startup_timeout = 60
    stable_seconds = 120

    def __init__(self, executable, origin, protocol, runtime_dir):
        self.executable = str(executable)
        self.origin = origin
        self.protocol = protocol
        self.runtime_dir = Path(runtime_dir)
        self.public_base = ""
        self._state = "stopped"
        self._message = "扫码入口已关闭"
        self._retry_at = 0
        self._task = None
        self._log = logging.Logger("quick-tunnel")
        self._handler = None

    def status(self):
        remaining = max(0, math.ceil(self._retry_at - time.monotonic()))
        return {"state": self._state, "message": self._message, "retryInSeconds": remaining}

    def _atomic_write(self, filename, content):
        path = None
        try:
            with tempfile.NamedTemporaryFile(
                mode="w", encoding="ascii", dir=self.runtime_dir, delete=False,
            ) as output:
                path = output.name
                output.write(content)
            os.replace(path, self.runtime_dir / filename)
        except OSError as error:
            self._log.warning("Could not write %s (%s)", filename, type(error).__name__)
        finally:
            if path:
                with suppress(OSError):
                    os.unlink(path)

    def _withdraw(self, force=False):
        was_ready = bool(self.public_base)
        self.public_base = ""
        if was_ready or force:
            self._atomic_write("public-url.txt", "")

    def start(self):
        if self._task and not self._task.done():
            return
        self.runtime_dir.mkdir(parents=True, exist_ok=True)
        try:
            self._handler = RotatingFileHandler(
                self.runtime_dir / "tunnel.log", maxBytes=256 * 1024, backupCount=1, encoding="utf-8",
            )
            self._handler.setFormatter(logging.Formatter("%(asctime)s %(levelname)s %(message)s"))
            self._log.addHandler(self._handler)
        except OSError:
            self._handler = None
        self._withdraw(force=True)
        self._state, self._message = "starting", "正在建立手机扫码入口"
        self._task = asyncio.create_task(self._supervise())

    async def close(self):
        if self._task:
            self._task.cancel()
            with suppress(asyncio.CancelledError):
                await self._task
            self._task = None
        self._withdraw()
        self._state, self._message, self._retry_at = "stopped", "扫码入口已关闭", 0
        if self._handler:
            self._log.removeHandler(self._handler)
            self._handler.close()
            self._handler = None

    def _command(self):
        return [self.executable, "tunnel", "--url", self.origin, "--no-autoupdate",
                "--protocol", self.protocol, "--edge-ip-version", "4"]

    async def _attempt(self):
        reason = "隧道连接已退出"
        rate_delay = 0
        stable = False
        process = await asyncio.create_subprocess_exec(
            *self._command(), stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.STDOUT,
            creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
            limit=512 * 1024,
        )
        close_job = None
        try:
            # Short-lived failures can already have exited by the time Windows opens the PID.
            try:
                close_job = _child_job(process.pid)
            except OSError as error:
                self._log.warning("Child lifetime tracking unavailable (OS error %s)", error.errno)
            address = ""
            registered = False
            ready_since = None
            deadline = time.monotonic() + self.startup_timeout
            while True:
                timeout = None if self.public_base else max(0, deadline - time.monotonic())
                try:
                    raw = await asyncio.wait_for(process.stdout.readline(), timeout)
                except asyncio.TimeoutError:
                    if not rate_delay:
                        reason = "等待隧道注册超时"
                    break
                if not raw:
                    break
                line = raw.decode("utf-8", "replace").lower()
                # Only log known diagnostics. Raw output can include credentials or an HTML error page.
                if _RATE_LIMIT.search(line):
                    reason = "Cloudflare 临时隧道请求受限（429）"
                    rate_delay = max(rate_delay, 60)
                elif not rate_delay:
                    if "no such host" in line or "dns" in line and "failed" in line:
                        reason = "隧道域名解析失败"
                    elif "timeout" in line or "timed out" in line or "deadline exceeded" in line:
                        reason = "连接隧道服务超时"
                    elif "certificate" in line or "tls handshake" in line:
                        reason = "隧道安全连接失败"
                    elif "connection refused" in line or "connection reset" in line:
                        reason = "隧道网络连接被拒绝或中断"
                if rate_delay:
                    retry_after = _RETRY_AFTER.search(line)
                    if retry_after:
                        rate_delay = max(rate_delay, int(retry_after[1]))
                match = _URL.search(line)
                if match:
                    address = match[1]
                if any(marker in line for marker in _DISCONNECTED):
                    if ready_since is not None:
                        stable |= time.monotonic() - ready_since >= self.stable_seconds
                        deadline = time.monotonic() + self.startup_timeout
                        self._log.info("Connector lost registration; waiting for reconnect")
                    ready_since, registered = None, False
                    self._withdraw()
                    self._state, self._message = "starting", "隧道连接中断，正在重新连接"
                elif _REGISTERED in line:
                    registered = True
                if registered and address and not self.public_base:
                    self.public_base = address
                    self._atomic_write("public-url.txt", address + "\n")
                    self._state, self._message = "ready", "手机扫码入口已就绪"
                    self._log.info("HTTPS pairing endpoint registered")
                    ready_since = time.monotonic()
            if ready_since is not None:
                stable |= time.monotonic() - ready_since >= self.stable_seconds
        finally:
            self._withdraw()
            self._state, self._message = "starting", "正在恢复手机扫码入口"
            if close_job:
                close_job()
            if process.returncode is None:
                with suppress(ProcessLookupError, PermissionError):
                    process.kill()
            await process.communicate()
            self._log.info("Connector ended with exit code %s", process.returncode)
        return reason, rate_delay, stable

    def _retry_delay(self, failures, rate_delay):
        backoff = min(120, 5 * 2 ** min(failures - 1, 5))
        return max(rate_delay, backoff) + random.uniform(0, 3)

    async def _wait(self, reason, delay):
        self._state, self._message = "retrying", reason
        self._retry_at = time.monotonic() + delay
        self._log.warning("%s; retry in %d seconds", reason, math.ceil(delay))
        await asyncio.sleep(delay)
        self._retry_at = 0

    async def _supervise(self):
        # Preserve a server rate limit even if the user double-clicks the launcher again.
        cooldown = self.runtime_dir / "tunnel-retry-at.txt"
        try:
            deadline = int(cooldown.read_text(encoding="ascii"))
        except (OSError, ValueError):
            deadline = 0
        if deadline > time.time():
            await self._wait("Cloudflare 临时隧道请求受限（429）", deadline - time.time())
        failures = 0
        while True:
            self._state, self._message = "starting", "正在建立手机扫码入口"
            rate_delay, stable = 0, False
            try:
                reason, rate_delay, stable = await self._attempt()
            except FileNotFoundError:
                reason = "找不到 cloudflared 程序，请检查试玩包或隧道工具路径"
            except (OSError, ValueError) as error:
                reason = "隧道进程启动或运行失败"
                self._log.warning("Connector error: %s (OS error %s)", type(error).__name__, getattr(error, "errno", None))
            failures = 1 if stable else failures + 1
            delay = self._retry_delay(failures, rate_delay)
            if rate_delay:
                self._atomic_write(cooldown.name, str(math.ceil(time.time() + delay)))
            await self._wait(reason, delay)
