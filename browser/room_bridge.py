"""Outbound signalling for one game computer. Gameplay packets stay on WebRTC."""
import asyncio
import re
import time
from contextlib import suppress
from urllib.parse import urlencode, urlsplit

import aiohttp


FROM_PHONE = {'offer', 'ice-candidate', 'rtc-diagnostic', 'ping'}
TO_PHONE = {'answer', 'lan-changed', 'rtc-unavailable', 'pong'}


def valid_id(value):
    return isinstance(value, str) and re.fullmatch(r'[A-Za-z0-9_-]{1,128}', value) is not None


def pairing_origin(value):
    parsed = urlsplit(value)
    if (parsed.scheme != 'https' or not parsed.hostname or parsed.username is not None
            or parsed.password is not None or parsed.path not in ('', '/')
            or parsed.query or parsed.fragment):
        raise ValueError('WAND_PAIRING_URL must be an HTTPS origin.')
    return 'https://' + parsed.netloc


# AI辅助：协助把本机连接服务接入云端房间；实时动作继续通过局域网WebRTC传送。
class RoomBridge:
    def __init__(self, base_url, local_port, local_token):
        self.base_url = pairing_origin(base_url)
        self.local_ws = f'ws://127.0.0.1:{local_port}/ws'
        self.local_token = local_token
        self.urls = {}
        self.retry_at = 0
        self.message = '正在向固定配对服务申请房间。'
        self.task = None

    def status(self):
        return dict(state='ready' if self.urls else ('retrying' if self.retry_at else 'starting'),
                    message=self.message, baseUrl=self.base_url,
                    retryInSeconds=max(0, self.retry_at - time.monotonic()))

    def start(self):
        self.task = asyncio.create_task(self._run())

    async def close(self):
        if self.task is not None:
            self.task.cancel()
            await asyncio.gather(self.task, return_exceptions=True)
            self.task = None

    def _register(self, registration):
        if not isinstance(registration, dict) or registration.get('type') != 'room':
            raise ValueError('Invalid room confirmation')
        room, tokens = registration.get('room'), registration.get('tokens')
        if (not valid_id(room) or not isinstance(tokens, dict)
                or any(not valid_id(tokens.get(p)) for p in ('P1', 'P2'))
                or tokens['P1'] == tokens['P2']):
            raise ValueError('Invalid room or seats')
        self.urls = {p: f'{self.base_url}/phone?room={room}&player={p}#token={tokens[p]}'
                     for p in ('P1', 'P2')}
        self.message = '固定配对房间已就绪。'

    async def _run(self):
        delay = 1
        timeout = aiohttp.ClientTimeout(total=12, sock_connect=8)
        async with aiohttp.ClientSession(timeout=timeout, trust_env=False) as session:
            while True:
                self.retry_at = 0
                self.message = '正在向固定配对服务申请房间。'
                try:
                    host_ws = urlsplit(self.base_url)._replace(scheme='wss', path='/host').geturl()
                    async with session.ws_connect(host_ws,
                                                  heartbeat=15, max_msg_size=131072) as host:
                        registration = await asyncio.wait_for(host.receive_json(), timeout=10)
                        self._register(registration)
                        delay = 1
                        await self._serve(host, session)
                except (aiohttp.ClientError, OSError, asyncio.TimeoutError, ValueError, TypeError):
                    pass  # Report status without logging credentials, phone links, or SDP.
                finally:
                    self.urls.clear()
                self.message = '固定配对服务连接中断，正在重新申请房间。'
                self.retry_at = time.monotonic() + delay
                await asyncio.sleep(delay)
                delay = min(30, delay * 2)

    async def _serve(self, host, session):
        readers = {}
        sockets = {}

        async def forward_answers(peer, local):
            try:
                async for message in local:
                    if message.type == aiohttp.WSMsgType.TEXT:
                        data = message.json()
                        if isinstance(data, dict) and data.get('type') in TO_PHONE:
                            await host.send_json({'type': 'signal', 'peer': peer, 'data': data})
            except (ValueError, aiohttp.ClientError, ConnectionError):
                pass
            finally:
                if sockets.get(peer) is local:
                    sockets.pop(peer)
                    readers.pop(peer)
                    with suppress(aiohttp.ClientError, ConnectionError):
                        if not host.closed:
                            await host.send_json({'type': 'close', 'peer': peer})
                await local.close()

        async def disconnect(peer):
            task = readers.pop(peer, None)
            local = sockets.pop(peer, None)
            if task:
                task.cancel()
                await asyncio.gather(task, return_exceptions=True)
            if local:
                await local.close()

        try:
            async for message in host:
                if message.type != aiohttp.WSMsgType.TEXT:
                    continue
                frame = message.json()
                if not isinstance(frame, dict) or not valid_id(frame.get('peer')):
                    continue
                peer, kind = frame['peer'], frame.get('type')
                if kind == 'join':
                    if peer in sockets:
                        continue
                    player, client = frame.get('player'), frame.get('client')
                    if player not in ('P1', 'P2') or not valid_id(client) or len(client) > 80 or len(sockets) >= 2:
                        await host.send_json({'type': 'close', 'peer': peer})
                        continue
                    params = dict(player=player, client=client, token=self.local_token)
                    try:
                        local = await asyncio.wait_for(
                            session.ws_connect(self.local_ws + '?' + urlencode(params), heartbeat=15), 4)
                    except (aiohttp.ClientError, OSError, asyncio.TimeoutError):
                        await host.send_json({'type': 'close', 'peer': peer})
                        continue
                    sockets[peer] = local
                    readers[peer] = asyncio.create_task(forward_answers(peer, local))
                elif kind == 'leave':
                    await disconnect(peer)
                elif kind == 'signal' and peer in sockets:
                    data = frame.get('data')
                    if isinstance(data, dict) and data.get('type') in FROM_PHONE:
                        try:
                            await sockets[peer].send_json(data)
                        except (aiohttp.ClientError, ConnectionError):
                            await disconnect(peer)
                            await host.send_json({'type': 'close', 'peer': peer})
        finally:
            # Withdraw the QR immediately, even if a peer is still cleaning up.
            self.urls.clear()
            for peer in list(sockets):
                await disconnect(peer)
