"""Local HTTP integration checks. Does not launch Unity or a public tunnel.

Run with the same Python environment as relay.py:
    python browser/test_desktop_routes.py
"""
import asyncio
import os
from pathlib import Path
import sys
from urllib.parse import urlsplit, quote
from unittest.mock import patch

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
os.environ['WAND_LAN_IP'] = ''
os.environ['WAND_ACK_PORT'] = '0'
from aiohttp.test_utils import TestServer, TestClient
import relay
import battle_launcher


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

            # Exercise launch validation/lifecycle without spawning a game or taking its UDP port.
            class Process:
                stopped=False
                def poll(self): return 0 if self.stopped else None
            process=Process()
            body={'mode':'dual','song':battle_launcher.SONG,'scene':'Chamber'}
            original_is_file=Path.is_file
            def build_exists(path):
                return path==battle_launcher.ROOT/'Build/BrowserControl/RhythmWand.exe' or original_is_file(path)
            with patch.object(Path,'is_file',autospec=True,side_effect=build_exists), \
                 patch.object(battle_launcher.subprocess,'Popen',return_value=process) as launch, patch.dict(os.environ,{'WAND_POSE_PORT':'0'}):
                response=await client.post('/battle/start',json=body,headers={'Origin':'https://unrelated.example'})
                assert response.status==403 and launch.call_count==0
                response=await client.post('/battle/start',json=body,headers={'Host':'public-tunnel.example'})
                assert response.status==403 and launch.call_count==0
                response=await client.post('/battle/start',json={**body,'song':'not-playable'})
                assert response.status==400 and launch.call_count==0
                response=await client.post('/battle/start',json=body)
                assert response.status==200 and (await response.json())['running']
                assert launch.call_count==1
                args=launch.call_args.args[0]
                assert args[args.index('--rw-scene')+1]=='Chamber' and '--rw-token' not in args
                if os.name=='nt': assert launch.call_args.kwargs['startupinfo'].wShowWindow==1
                response=await client.post('/battle/start',json=body)
                assert response.status==200 and launch.call_count==1
                response=await client.post('/battle/start',json={**body,'mode':'single'})
                assert response.status==409 and launch.call_count==1
                for count,song in enumerate(battle_launcher.SONGS[1:],start=2):
                    response=await client.post('/battle/start',json={**body,'song':song})
                    assert response.status==409 and launch.call_count==count-1
                    process.stopped=True;process=Process();launch.return_value=process
                    response=await client.post('/battle/start',json={**body,'song':song})
                    assert response.status==200 and (await response.json())['song']==song
                    args=launch.call_args.args[0]
                    assert args[args.index('--rw-song')+1]==song and launch.call_count==count
            print('PASS: local-only game launch, all songs, validation, one process and mode/song conflict')


if __name__ == '__main__':
    asyncio.run(run())
