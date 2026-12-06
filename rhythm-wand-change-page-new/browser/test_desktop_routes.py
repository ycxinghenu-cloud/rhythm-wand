"""Local HTTP integration checks. Does not launch Unity or a public tunnel.

Run with the same Python environment as relay.py:
    python browser/test_desktop_routes.py
"""
import asyncio
import io
import os
from pathlib import Path
import sys
from types import SimpleNamespace
from urllib.parse import urlsplit, quote
from unittest.mock import patch

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
os.environ['WAND_LAN_IP'] = ''
os.environ['WAND_ACK_PORT'] = '0'
from aiohttp.test_utils import TestServer, TestClient
from PIL import Image
import relay
import battle_launcher


async def run():
    async with TestServer(relay.app, host='127.0.0.1') as server:
        relay.HTTP_PORT = server.port
        async with TestClient(server) as client:
            desktop = (ROOT / 'web/desktop/host.html').read_bytes()
            for url in ('/', '/host.html', '/pair', '/results'):
                response = await client.get(url)
                assert response.status == 200, (url, response.status)
                assert await response.read() == desktop
            response = await client.get('/pair/basic')
            assert await response.read() == (ROOT / 'web/pair.html').read_bytes()
            tunnel = SimpleNamespace(public_base='', status=lambda: {})
            with patch.object(relay, 'TUNNEL_MODE', 'quick'), patch.object(relay, 'tunnel_manager', tunnel):
                for state, origin in [('starting', ''), ('ready', 'https://room-a.example'),
                                      ('retrying', ''), ('ready', 'https://room-b.example')]:
                    tunnel.public_base = origin
                    tunnel.status = lambda: dict(state=state, message='QR', retryInSeconds=5 if state=='retrying' else 0)
                    info = await (await client.get('/info')).json()
                    assert info['tunnel']['state'] == state and info['relayPid'] == os.getpid()
                    for player in ('P1','P2'):
                        url = info['players'][player]['url']
                        qr = await client.get('/qr.png?player=' + player)
                        assert qr.headers['Cache-Control'] == 'no-store'
                        if not origin:
                            assert url == '' and qr.status == 503
                            continue
                        assert url == f'{origin}/phone?token={relay.TOKEN}&player={player}'
                        parts = urlsplit(url)
                        response = await client.get(parts.path + '?' + parts.query)
                        assert response.status == 200
                        assert await response.read() == (ROOT / 'web/phone.html').read_bytes()
                        assert qr.status == 200
                        with Image.open(io.BytesIO(await qr.read())) as image:
                            assert image.format == 'PNG'
                            image.verify()
            for headers in ({}, {'X-Wand-Stop-Key':'wrong'}, {'X-Wand-Stop-Key': relay.STOP_KEY, 'Origin':'https://example.org'},
                            {'X-Wand-Stop-Key':relay.STOP_KEY, 'Host':'public-tunnel.example'}):
                assert (await client.post('/runtime/stop', headers=headers)).status == 403
            assert not relay.stop_requested.is_set()
            tunnel_headers = {'Host': 'public-tunnel.example'}
            response = await client.get('/orientation.mjs', headers=tunnel_headers)
            assert response.status == 200 and response.content_type == 'text/javascript'
            assert await response.read() == (ROOT / 'web/orientation.mjs').read_bytes()
            for name, expected_size in (('logo.webp', (720, 240)), ('mode-buttons.webp', (720, 540)),
                                        ('mode-buttons-hover.webp', (720, 540))):
                response = await client.get('/phone-assets/' + name, headers=tunnel_headers)
                assert response.status == 200 and response.content_type == 'image/webp', name
                data = await response.read()
                assert len(data) < 128 * 1024, (name, len(data))
                with Image.open(io.BytesIO(data)) as image:
                    assert image.format == 'WEBP' and image.size == expected_size, name
                    minimum_alpha, maximum_alpha = image.getchannel('A').getextrema()
                    assert minimum_alpha == 0 and maximum_alpha >= 250, name
            for name, path in (('logo.png', 'pics/Logo.png'), ('mode-buttons.png', 'images/mode-buttons.png'),
                               ('mode-buttons-hover.png', 'images/mode-buttons-hover.png')):
                response = await client.get('/phone-assets/' + name, headers={'Host': 'public-tunnel.example'})
                assert response.status == 200 and response.content_type == 'image/png', name
                assert await response.read() == (ROOT / 'web/desktop' / path).read_bytes(), name
            response = await client.get('/phone-assets/host.html', headers={'Host': 'public-tunnel.example'})
            assert response.status == 404
            print('PASS: P1/P2 phone and QR codes, sensor module MIME, mobile WebP and legacy PNG assets, pairing routes')

            for path in (ROOT / 'web/desktop').rglob('*'):
                if not path.is_file() or path.name == 'host.html':
                    continue
                url = '/' + quote(path.relative_to(ROOT / 'web/desktop').as_posix())
                response = await client.get(url)
                assert response.status == 200, (url, response.status)
                assert await response.read() == path.read_bytes(), url
                if path.suffix in ('.webm', '.mp3', '.ogg'):
                    partial = await client.get(url, headers={'Range': 'bytes=0-31'})
                    assert partial.status == 206 and len(await partial.read()) == 32
                if path.suffix in ('.js', '.mjs'):
                    assert 'javascript' in response.headers['Content-Type']
            print('PASS: all desktop assets, JavaScript MIME types and audio/video range requests')

            for url in ('/', '/host.html', '/pair', '/pair/basic', '/info', '/host.js',
                        '/styles.css', '/pics/Logo.png', '/map-library.js', '/map.css',
                        '/maps/Chamber.jpg', '/qr.png?player=P1', '/results',
                        '/results.css', '/images/results-parchment.png', '/images/history-parchment.png'):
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
                response=await client.post('/battle/start',json={**body,'scene':'BattleBridge'})
                assert response.status==409 and launch.call_count==1
                response=await client.post('/battle/start',json={k:v for k,v in body.items() if k!='scene'})
                assert response.status==200 and (await response.json())['scene']=='Chamber' and launch.call_count==1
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
                origin = str(client.make_url('/')).rstrip('/')
                headers = {'Origin':origin,'X-Wand-Return-Page':'1'}
                for view in ('menu','select','results'):
                    process.stopped=True;process=Process();launch.return_value=process
                    started=await (await client.post('/battle/start',json=body,headers=headers)).json()
                    key=started['returnKey']
                    assert key == launch.call_args.kwargs['env']['WAND_DESKTOP_RETURN_KEY']
                    other=await (await client.post('/battle/start',json=body,headers=headers)).json()
                    assert 'returnKey' not in other and 'returnKey' not in await (await client.get('/battle/status')).json()
                    url='/battle/return/'+view
                    assert (await client.post(url,json={},headers={'X-Wand-Return-Key':'stale'})).status==410
                    result={'songId':body['song'],'players':[{'score':'30.00'},{'score':'42.00'}]}
                    delivery=asyncio.create_task(client.post(url,json=result if view=='results' else {},
                                                             headers={'X-Wand-Return-Key':key}))
                    async with client.ws_connect('/battle/desktop/'+key,origin=origin) as page:
                        event=await page.receive_json(timeout=2)
                        assert event['view']==view and event['mode']=='dual'
                        if view=='results': assert event['result']==result
                        assert not delivery.done()
                        await page.send_str('received')
                        assert (await delivery).status==204
                process.stopped=True;process=Process();launch.return_value=process
                key=(await (await client.post('/battle/start',json=body,headers=headers)).json())['returnKey']
                async with client.ws_connect('/battle/desktop/'+key,origin=origin):
                    pass  # The player closed the original tab before returning.
                response=await client.post('/battle/return/menu',json={},headers={'X-Wand-Return-Key':key})
                assert response.status==410 and not relay.stop_requested.is_set()
            print('PASS: local-only game launch, all songs, validation, one process and mode/song/scene conflicts')
            print('PASS: originating tab alone receives menu, song selection and scores; closed tab permits fallback')


if __name__ == '__main__':
    asyncio.run(run())
