"""Local HTTP integration checks. Does not launch Unity or a public tunnel.

Run with the same Python environment as relay.py:
    python browser/test_desktop_routes.py
"""
import asyncio
import os
from pathlib import Path
import sys
from urllib.parse import urlsplit, quote

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
os.environ['WAND_LAN_IP'] = ''
os.environ['WAND_ACK_PORT'] = '0'
from aiohttp.test_utils import TestServer, TestClient
import relay


async def run():
    async with TestServer(relay.app, host='127.0.0.1') as server:
        relay.HTTP_PORT = server.port
        async with TestClient(server) as client:
            desktop = (ROOT / 'web/desktop/host.html').read_bytes()
            for url in ('/', '/host.html', '/pair'):
                response = await client.get(url)
                assert response.status == 200, (url, response.status)
                assert await response.read() == desktop
            response = await client.get('/pair/basic')
            assert await response.read() == (ROOT / 'web/pair.html').read_bytes()
            info = await (await client.get('/info')).json()
            for player in ('P1', 'P2'):
                parts = urlsplit(info['players'][player]['url'])
                response = await client.get(parts.path + '?' + parts.query)
                assert response.status == 200
                assert await response.read() == (ROOT / 'web/phone.html').read_bytes()
                qr = await client.get('/qr.png?player=' + player)
                assert qr.status == 200 and (await qr.read()).startswith(b'\x89PNG')
            response = await client.get('/orientation.mjs')
            assert await response.read() == (ROOT / 'web/orientation.mjs').read_bytes()
            print('PASS: desktop routes and legacy pair page; P1/P2 still serve the original phone and sensor module')

            for path in (ROOT / 'web/desktop').rglob('*'):
                if not path.is_file() or path.name == 'host.html':
                    continue
                url = '/' + quote(path.relative_to(ROOT / 'web/desktop').as_posix())
                response = await client.get(url)
                assert response.status == 200, (url, response.status)
                assert await response.read() == path.read_bytes(), url
                if path.suffix in ('.webm', '.mp3'):
                    partial = await client.get(url, headers={'Range': 'bytes=0-31'})
                    assert partial.status == 206 and len(await partial.read()) == 32
                if path.suffix in ('.js', '.mjs'):
                    assert 'javascript' in response.headers['Content-Type']
            print('PASS: all desktop assets, JavaScript MIME types and audio/video range requests')

            for url in ('/', '/host.html', '/pair', '/pair/basic', '/info', '/host.js',
                        '/styles.css', '/pics/Logo.png', '/qr.png?player=P1'):
                response = await client.get(url, headers={'Host': 'public-tunnel.example'})
                assert response.status == 403, (url, response.status)
            response = await client.get('/phone?token=' + relay.TOKEN + '&player=P2',
                                        headers={'Host': 'public-tunnel.example'})
            assert response.status == 200
            response = await client.get('/phone?token=wrong&player=P1')
            assert response.status == 403
            response = await client.get('/qr.png?player=P3')
            assert response.status == 400
            for url in ('/pics/..%2F..%2Frelay.py', '/music/..%2F..%2F..%2Frelay.py'):
                response = await client.get(url)
                assert response.status in (403, 404), (url, response.status)
            print('PASS: computer UI stays local; public phone entry preserved; invalid tokens and traversal rejected')


if __name__ == '__main__':
    asyncio.run(run())
