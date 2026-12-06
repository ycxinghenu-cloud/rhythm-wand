import asyncio
import json
import os
import socket
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from aiohttp import ClientSession, web
from aiohttp.test_utils import TestClient, TestServer

import battle_launcher
import result_history


class HistoryRoutesTest(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.history_path = Path(self.temp.name) / 'history.json'
        self.path_patch = patch.object(result_history, 'HISTORY_PATH', self.history_path)
        self.path_patch.start()
        app = web.Application()
        result_history.register_history_routes(app, lambda request: None)
        self.client = TestClient(TestServer(app))
        await self.client.start_server()
        self.origin = {'Origin': str(self.client.make_url('/')).rstrip('/')}

    async def asyncTearDown(self):
        await self.client.close()
        self.path_patch.stop()
        self.temp.cleanup()

    async def test_rounds_survive_reload_deduplicate_and_keep_both_players(self):
        solo = {'resultId': 'one', 'finishedAt': '2026-01-02T00:00:00Z',
                'songId': 'song', 'mode': 'single', 'players': [{'id': 'P1', 'score': '100'}]}
        dual = {'resultId': 'two', 'finishedAt': '2026-01-03T00:00:00Z',
                'songId': 'song', 'mode': 'dual',
                'players': [{'id': 'P1', 'score': '10'}, {'id': 'P2', 'score': '20'}]}
        legacy = {'title': 'old', 'players': [{'score': '50'}]}
        for result in (solo, dual, solo, legacy, legacy):
            response = await self.client.post('/history', json=result, headers=self.origin)
            self.assertEqual(response.status, 200)
        records = await (await self.client.get('/history')).json()
        self.assertEqual([entry['result'] for entry in records], [solo, dual, legacy])
        self.assertEqual(json.loads(self.history_path.read_text(encoding='utf-8')), records)
        self.assertEqual((await self.client.post('/history', json=solo)).status, 403)
        self.assertEqual((await self.client.post('/history', json={}, headers=self.origin)).status, 400)

    async def test_corrupt_history_reports_error_without_overwriting(self):
        self.history_path.write_text('broken', encoding='utf-8')
        self.assertEqual((await self.client.get('/history')).status, 500)
        response = await self.client.post('/history', json={'songId': 'x', 'players': [{'score': '1'}]},
                                          headers=self.origin)
        self.assertEqual(response.status, 500)
        self.assertEqual(self.history_path.read_text(encoding='utf-8'), 'broken')


class QuitRouteTest(unittest.IsolatedAsyncioTestCase):
    async def test_quit_rejects_foreign_origin_and_stops_owned_process(self):
        stopped = asyncio.Event()
        app = web.Application()
        battle_launcher.register_battle_routes(app, lambda request: None)
        async with TestClient(TestServer(app)) as client:
            origin = {'Origin': str(client.make_url('/')).rstrip('/')}
            class Process:
                running = True
                def poll(self):
                    return None if self.running else 0
                def terminate(self):
                    self.running = False
                def wait(self, timeout):
                    return 0
            process = Process()
            async def stop_relay(port):
                self.assertEqual(port, client.server.port)
                stopped.set()
            with patch.object(battle_launcher, 'stop_local_relay', side_effect=stop_relay) as stop, \
                 patch.object(Path, 'is_file', return_value=True), \
                 patch.object(battle_launcher.subprocess, 'Popen', return_value=process), \
                 patch.dict('os.environ', {'WAND_POSE_PORT': '0'}):
                response = await client.post('/battle/start', json={
                    'song': battle_launcher.SONG, 'mode': 'single'}, headers=origin)
                self.assertEqual(response.status, 200)
                self.assertEqual((await client.post('/battle/quit', headers={'Origin': 'http://other'})).status, 403)
                stale = await client.post('/battle/quit', headers={**origin, 'X-Wand-Instance': 'earlier-launch'})
                self.assertEqual(await stale.json(), {'stopping': False, 'alreadyStopped': True})
                self.assertTrue(process.running)
                stop.assert_not_awaited()
                status = await (await client.get('/battle/status')).json()
                headers = {**origin, 'X-Wand-Instance': status['instanceId']}
                responses = await asyncio.gather(*(client.post('/battle/quit', headers=headers) for _ in range(2)))
                for response in responses:
                    self.assertEqual(response.status, 200)
                    self.assertEqual(await response.json(), {'stopping': True})
                stop.assert_awaited_once()
                self.assertFalse(process.running)
                await asyncio.wait_for(stopped.wait(), timeout=2)

    async def test_real_relay_quit_stops_service(self):
        def unused_port(kind):
            with socket.socket(socket.AF_INET, kind) as sock:
                sock.bind(('127.0.0.1', 0))
                return sock.getsockname()[1]

        with tempfile.TemporaryDirectory() as runtime:
            port = unused_port(socket.SOCK_STREAM)
            env = dict(os.environ, WAND_LAN_IP='', WAND_HTTP_PORT=str(port),
                       WAND_ACK_PORT=str(unused_port(socket.SOCK_DGRAM)),
                       WAND_TUNNEL_MODE='off', WAND_RUNTIME_DIR=runtime)
            process = await asyncio.create_subprocess_exec(
                sys.executable, '-u', str(Path(__file__).with_name('relay.py')),
                env=env, stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.PIPE)
            base = f'http://127.0.0.1:{port}'
            try:
                async with ClientSession() as client:
                    for _ in range(100):
                        if process.returncode is not None:
                            stdout, stderr = await process.communicate()
                            self.fail(f'Relay exited before startup: {stdout!r} {stderr!r}')
                        try:
                            async with client.get(base + '/info') as response:
                                self.assertEqual(response.status, 200)
                            break
                        except OSError:
                            await asyncio.sleep(.1)
                    else:
                        self.fail('Relay did not start')
                    async with client.post(base + '/battle/quit', headers={'Origin': base}) as response:
                        self.assertEqual(response.status, 200, await response.text())
                        self.assertEqual(await response.json(), {'stopping': True})
                    await asyncio.wait_for(process.wait(), timeout=10)
                    stdout, stderr = await process.communicate()
                    self.assertEqual(process.returncode, 0, f'{stdout!r} {stderr!r}')
                    self.assertFalse((Path(runtime) / 'relay-stop.key').exists())
            finally:
                if process.returncode is None:
                    process.terminate()
                    await process.wait()


if __name__ == '__main__':
    unittest.main()
