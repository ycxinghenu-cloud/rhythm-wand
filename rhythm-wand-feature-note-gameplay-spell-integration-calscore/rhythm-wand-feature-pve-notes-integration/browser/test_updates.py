"""Real local HTTP feed + signed delta, rollback and loopback API checks."""
import asyncio
import base64
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
import importlib.util
import json
import os
from pathlib import Path
import sys
import subprocess
import tempfile
import threading
import unittest

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey
from update_core import (apply_update, check_update, prepare_update, read_json, recover_pending,
                         sha256, UpdateError, validate_path, validate_url, write_json)
from update_service import register_update_routes
from aiohttp import web
from aiohttp.test_utils import TestServer, TestClient


class QuietHandler(SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass


class UpdaterTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='wand-update-test-')
        self.base = Path(self.temp.name)
        self.game = self.base / '游戏 中文 空格'
        self.feed = self.base / 'feed'
        (self.feed / 'objects').mkdir(parents=True)
        (self.game / 'browser/web').mkdir(parents=True)
        (self.game / 'browser/web/keep.txt').write_text('same')
        (self.game / 'browser/web/change.txt').write_text('old')
        (self.game / 'browser/web/remove.txt').write_text('obsolete')
        (self.game / 'update-config.json').write_text('{"manifestUrl":"preserve me"}')
        (self.game / 'player-save.json').write_text('keep player data')
        self.key = Ed25519PrivateKey.generate()
        self.pub = base64.b64encode(self.key.public_key().public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)).decode()
        self.old = self.release('1.0.0', [('browser/web/keep.txt', b'same'), ('browser/web/change.txt', b'old'), ('browser/web/remove.txt', b'obsolete')])
        write_json(self.game / 'release.json', self.old)
        self.new = self.release('1.0.1', [('browser/web/keep.txt', b'same'), ('browser/web/change.txt', b'new'), ('browser/web/new.txt', b'added')])
        self.publish(self.new)
        self.server = ThreadingHTTPServer(('127.0.0.1', 0), partial(QuietHandler, directory=str(self.feed)))
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.url = f'http://127.0.0.1:{self.server.server_port}/latest.json'

    def release(self, version, files):
        items = []
        import hashlib
        for name, data in files:
            digest = hashlib.sha256(data).hexdigest()
            (self.feed / 'objects' / digest).write_bytes(data)
            items.append({'path': name, 'sha256': digest, 'size': len(data)})
        return {'schema': 1, 'product': 'rhythm-wand', 'platform': 'windows-x64', 'version': version,
                'publicKey': self.pub, 'files': items, 'notes': '本地升级测试'}

    def publish(self, release, key=None):
        payload = json.dumps(release, ensure_ascii=False).encode()
        write_json(self.feed / 'latest.json', {'payload': base64.b64encode(payload).decode(),
                                             'signature': base64.b64encode((key or self.key).sign(payload)).decode()})

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join()
        self.temp.cleanup()

    def prepared(self, name='one'):
        plan = check_update(self.game, self.url)
        stage = self.game / 'browser/runtime/updates' / name
        path = prepare_update(self.game, stage, plan, self.url)
        return plan, read_json(path)

    def test_incremental_and_user_data(self):
        plan, job = self.prepared()
        self.assertEqual(plan['bytes'], 8)
        self.assertEqual({x['path'] for x in plan['changed']}, {'browser/web/change.txt', 'browser/web/new.txt'})
        self.assertEqual(plan['removed'], ['browser/web/remove.txt'])
        self.assertFalse((Path(job['stage']) / 'files/browser/web/keep.txt').exists())
        apply_update(job)
        self.assertEqual(read_json(self.game / 'release.json')['version'], '1.0.1')
        self.assertEqual((self.game / 'browser/web/change.txt').read_text(), 'new')
        self.assertFalse((self.game / 'browser/web/remove.txt').exists())
        self.assertEqual((self.game / 'player-save.json').read_text(), 'keep player data')
        self.assertEqual(read_json(self.game / 'update-config.json')['manifestUrl'], 'preserve me')
        self.assertIsNone(check_update(self.game, self.url)['release'])
        self.publish(self.old)
        self.assertIsNone(check_update(self.game, self.url)['release'])

    def test_rollback_and_restart_recovery(self):
        _, job = self.prepared()
        with self.assertRaises(OSError):
            apply_update(job, fail_after=2)
        self.assertEqual(read_json(self.game / 'release.json')['version'], '1.0.0')
        self.assertEqual((self.game / 'browser/web/change.txt').read_text(), 'old')
        self.assertFalse((self.game / 'browser/web/new.txt').exists())
        self.assertTrue((self.game / 'browser/web/remove.txt').exists())
        stage = Path(job['stage'])
        write_json(self.game / 'browser/runtime/update-journal.json', {'stage': str(stage),
                   'entries': [{'path': 'browser/web/change.txt', 'existed': True}]})
        (self.game / 'browser/web/change.txt').write_text('partial update')
        self.assertTrue(recover_pending(self.game))
        self.assertEqual((self.game / 'browser/web/change.txt').read_text(), 'old')

    def test_tampered_signature_and_download(self):
        self.publish(self.new, Ed25519PrivateKey.generate())
        with self.assertRaisesRegex(UpdateError, '签名'):
            check_update(self.game, self.url)
        self.publish(self.new)
        (self.feed / 'objects' / self.new['files'][1]['sha256']).write_bytes(b'bad')
        with self.assertRaisesRegex(UpdateError, '校验'):
            self.prepared()
        self.assertEqual((self.game / 'browser/web/change.txt').read_text(), 'old')

    def test_paths_and_protected_files(self):
        for bad in ('../bad', 'browser/../../bad', 'C:/bad', '/bad', 'browser/runtime/processes.json',
                    'update-config.json', 'player-save.json', 'browser/CON', 'browser/a:stream', 'browser/a.', 'browser\\x'):
            with self.subTest(path=bad), self.assertRaises(UpdateError):
                validate_path(bad)
        for bad in ('http://example.org/update', 'file:///C:/bad', 'https://user:password@example.org/latest.json'):
            with self.subTest(url=bad), self.assertRaises(UpdateError):
                validate_url(bad)
        self.new['files'][1]['path'] = '../bad'
        self.publish(self.new)
        with self.assertRaises(UpdateError):
            check_update(self.game, self.url)

    def test_download_interrupted(self):
        (self.feed / 'objects' / self.new['files'][2]['sha256']).unlink()
        with self.assertRaises(Exception):
            self.prepared()
        self.assertEqual(read_json(self.game / 'release.json')['version'], '1.0.0')
        self.assertEqual((self.game / 'browser/web/change.txt').read_text(), 'old')

    def test_http_api_local_and_csrf(self):
        async def run():
            app = web.Application()
            def local_only(request):
                if request.host != f'127.0.0.1:{server.port}':
                    raise web.HTTPForbidden()
            register_update_routes(app, local_only, self.game)
            async with TestServer(app, host='127.0.0.1') as server:
                async with TestClient(server) as client:
                    self.assertEqual((await client.get('/updates/state', headers={'Host':'public.example'})).status, 403)
                    token = (await (await client.get('/updates/state')).json())['token']
                    self.assertEqual((await client.post('/updates/check')).status, 403)
                    self.assertEqual((await client.post('/updates/check', headers={'Origin':'https://evil.example', 'X-Wand-Update-Token':token})).status, 403)
                    write_json(self.game / 'update-config.json', {'manifestUrl': ''})
                    headers = {'Origin':f'http://127.0.0.1:{server.port}', 'X-Wand-Update-Token':token}
                    self.assertEqual((await client.post('/updates/check', headers=headers)).status, 202)
                    await asyncio.sleep(.1)
                    self.assertEqual((await (await client.get('/updates/state')).json())['state'], 'unconfigured')
                    write_json(self.game / 'update-config.json', {'manifestUrl': self.url})
                    await client.post('/updates/check', headers=headers)
                    for _ in range(50):
                        state = await (await client.get('/updates/state')).json()
                        if state['state'] == 'available':
                            break
                        await asyncio.sleep(.05)
                    self.assertEqual(state['state'], 'available')
                    self.assertEqual(state['availableVersion'], '1.0.1')
        asyncio.run(run())

    def test_worker_reports_preinstall_validation_failure(self):
        _, job = self.prepared()
        # A file changes after checking: fail visibly without partly installing.
        (self.game / 'browser/web/keep.txt').write_text('changed after check')
        result = subprocess.run([sys.executable, str(ROOT / 'update_worker.py'), '--job',
                                 str(Path(job['stage']) / 'job.json'), '--no-stop', '--no-restart'],
                                capture_output=True, text=True, timeout=20)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(read_json(self.game / 'browser/runtime/update-status.json')['state'], 'error')
        self.assertEqual(read_json(self.game / 'release.json')['version'], '1.0.0')
        self.assertEqual((self.game / 'browser/web/change.txt').read_text(), 'old')
        self.assertEqual((self.game / 'player-save.json').read_text(), 'keep player data')


if __name__ == '__main__':
    unittest.main(verbosity=2)
