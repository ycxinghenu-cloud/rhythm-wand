"""Isolated LAN regression; two peers run on this PC, not phone acceptance."""
import argparse
import asyncio
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import time
import uuid
from urllib.parse import urlsplit, parse_qs

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT/'vendor'))
from aiohttp import ClientSession, WSServerHandshakeError
from aiortc import RTCPeerConnection, RTCSessionDescription, RTCConfiguration
from lan_rtc import configure_lan


async def run(address):
    configure_lan(address)
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', 0))
        port = probe.getsockname()[1]
    udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    udp.bind(('127.0.0.1', 0)); udp.setblocking(False)
    (ROOT/'runtime').mkdir(exist_ok=True)
    log_path = ROOT/'runtime/connection-test.log'
    log = log_path.open('w', encoding='utf-8')
    temporary = tempfile.TemporaryDirectory(prefix='magic-ui-test-')
    env = dict(os.environ, WAND_LAN_IP=address, WAND_HTTP_PORT=str(port),
               WAND_POSE_PORT=str(udp.getsockname()[1]), WAND_RUNTIME=temporary.name)
    process = subprocess.Popen([sys.executable, '-u', str(ROOT/'relay.py')],
                               env=env, stdout=log, stderr=log)
    base = f'http://127.0.0.1:{port}'
    peers = []; sockets = []; heartbeats = []
    loop = asyncio.get_running_loop()
    try:
        async with ClientSession() as client:
            async def info():
                async with client.get(base+'/info') as response:
                    assert response.status == 200
                    return await response.json()
            for _ in range(60):
                try:
                    status = await info(); break
                except OSError: await asyncio.sleep(.1)
            else: raise AssertionError('Relay failed to start; inspect '+str(log_path))
            assert status['url'] is None
            async with client.get(base+'/qr.png') as response: assert response.status == 503
            # This origin is only in the isolated test runtime, never the real QR.
            Path(temporary.name, 'public-url.txt').write_text('https://test.example', encoding='utf-8')
            status = await info()
            query = parse_qs(urlsplit(status['url']).query)
            token, room = query['token'][0], query['room'][0]
            async with client.get(base+'/qr.png') as response:
                assert response.status == 200 and (await response.read()).startswith(b'\x89PNG')
            async with client.get(base+'/controller.html?'+urlsplit(status['url']).query) as response:
                assert response.status == 200
            async with client.get(base+'/controller.html?token=wrong') as response: assert response.status == 403
            async with client.get(base+'/info', headers={'Host':'test.example'}) as response: assert response.status == 403
            for path in ('/', '/host.js', '/song-library.js', '/menu.css', '/styles.css', '/arcane.css', '/motion-transport.mjs'):
                async with client.get(base+path) as response: assert response.status == 200, path
            print('PASS: no insecure QR fallback; authenticated phone entry; local-only room administration; UI assets')

            async def new_ws(owner, expected):
                ws = await client.ws_connect(base+f'/ws?room={room}&token={token}&client={owner}')
                sockets.append(ws)
                welcome = await ws.receive_json(timeout=3)
                if expected is None: assert welcome['type'] == 'room-full', welcome
                else: assert welcome == dict(type='welcome', player=expected, roomId=room), welcome
                return ws

            async def handshake(ws, hidden=False, trickle=True):
                pc = RTCPeerConnection(RTCConfiguration(iceServers=[])); peers.append(pc)
                pose = pc.createDataChannel('pose', ordered=False, maxRetransmits=0)
                control = pc.createDataChannel('control', ordered=True)
                opened = [asyncio.Event(), asyncio.Event()]
                messages = asyncio.Queue()
                pose.on('open', opened[0].set); control.on('open', opened[1].set)
                pose.on('message', lambda raw: messages.put_nowait(json.loads(raw)))
                await pc.setLocalDescription(await pc.createOffer())
                lines = []; candidates = []
                for line in pc.localDescription.sdp.splitlines():
                    if line.startswith('a=candidate:'):
                        candidates.append(dict(candidate=line[2:], sdpMid='0', sdpMLineIndex=0))
                        if hidden:
                            parts = line.split(); parts[4] = str(uuid.uuid4())+'.local'; line = ' '.join(parts)
                        if trickle: continue
                    if trickle and line == 'a=end-of-candidates': continue
                    lines.append(line)
                before = time.monotonic()
                await ws.send_json(dict(type='offer', sdp='\r\n'.join(lines)+'\r\n'))
                answer = await ws.receive_json(timeout=5)
                assert answer['type'] == 'answer', answer
                assert time.monotonic()-before < 1.5, 'Answer blocked on candidate resolution'
                if trickle:
                    await asyncio.sleep(.1)
                    for candidate in candidates: await ws.send_json(dict(type='ice-candidate', candidate=candidate))
                    await ws.send_json(dict(type='ice-candidate', candidate=None))
                await pc.setRemoteDescription(RTCSessionDescription(sdp=answer['sdp'], type='answer'))
                await asyncio.wait_for(asyncio.gather(*(event.wait() for event in opened)), 6)
                pose.send(json.dumps(dict(type='ping', sent=123)))
                assert await asyncio.wait_for(messages.get(), 2) == dict(type='pong', sent=123)
                async def keep_alive():
                    while pose.readyState == 'open':
                        pose.send(json.dumps(dict(type='ping', sent=0)))
                        await asyncio.sleep(.2)
                heartbeats.append(asyncio.create_task(keep_alive()))
                return pc, pose, control

            async def receive(kind, player):
                raw, _ = await asyncio.wait_for(loop.sock_recvfrom(udp, 4096), 2)
                packet = json.loads(raw)
                assert packet['type'] == kind and packet['playerId'] == player and packet['roomId'] == room, packet
                return packet

            async def quiet():
                try: raw, _ = await asyncio.wait_for(loop.sock_recvfrom(udp, 4096), .2)
                except asyncio.TimeoutError: return
                raise AssertionError('Unexpected UDP: '+raw.decode())

            motion = dict(type='motion', seq=1, timestamp=1234567, alpha=10, beta=20, gamma=30, screenAngle=0,
                          rotationRate=dict(alpha=1,beta=2,gamma=3),
                          acceleration=dict(x=.8,y=-.4,z=.2,available=True),
                          accelerationIncludingGravity=dict(x=.8,y=9.4,z=.2))
            owner1, owner2 = str(uuid.uuid4()), str(uuid.uuid4())
            ws1 = await new_ws(owner1, 'P1')
            pc1, dc1, control1 = await handshake(ws1, hidden=True, trickle=False)
            dc1.send(json.dumps(motion)); first = await receive('motion','P1')
            assert first['seq'] == 1 and first['clientTimestamp'] == motion['timestamp']
            for key in ('alpha','beta','gamma','screenAngle','rotationRate','acceleration','accelerationIncludingGravity'):
                assert first[key] == motion[key]
            for forbidden in (dict(motion,seq=2),dict(type='calibrate'),dict(type='cast',pressed=True)):
                await ws1.send_json(forbidden)
            await quiet()
            control1.send(json.dumps(dict(type='calibrate',eventSeq=1))); await receive('calibrate','P1')
            control1.send(json.dumps(dict(type='cast',pressed=True,eventSeq=2)))
            assert (await receive('cast','P1'))['pressed'] is True
            control1.send(json.dumps(dict(type='cast',pressed=True,eventSeq=2))); await quiet()
            control1.send(json.dumps(dict(type='cast',pressed=False,eventSeq=3)))
            assert (await receive('cast','P1'))['pressed'] is False
            print('PASS: first LAN connection despite unresolved mDNS; original Unity motion schema; reliable controls; no WSS actions')

            ws2 = await new_ws(owner2, 'P2'); pc2, dc2, control2 = await handshake(ws2)
            dc2.send(json.dumps(motion)); await receive('motion','P2')
            await new_ws(str(uuid.uuid4()), None)
            # WS loss alone must leave direct motion alive.
            await ws1.close()
            dc1.send(json.dumps(dict(motion,seq=2))); second = await receive('motion','P1')
            assert second['seq'] == 2
            # Same page reclaims its seat even before the old handler finishes.
            ws1b = await new_ws(owner1, 'P1'); pc1b, dc1b, control1b = await handshake(ws1b)
            dc1b.send(json.dumps(motion)); third = await receive('motion','P1')
            assert third['seq'] == 3, 'Unity sequence must not reset with a new browser stream'
            dc2.send(json.dumps(dict(motion,seq=2))); await receive('motion','P2')
            await asyncio.sleep(.2)
            await new_ws(str(uuid.uuid4()), None)
            print('PASS: two players; full-room protection; LAN survives WSS loss; same-page reconnect keeps P1 and increasing Unity sequence; P2 unaffected')

            for invalid in (motion,dict(motion,seq=2,beta=900),dict(motion,seq=3,timestamp=-1),
                            dict(motion,seq=4,acceleration=dict(x=float('nan'),y=0,z=0,available=True))):
                dc1b.send(json.dumps(invalid))
            await quiet()
            dc1b.send(json.dumps(dict(motion,seq=5))); await receive('motion','P1')
            assert (await info())['players']['P1']['connected']
            control1b.send(json.dumps(dict(type='cast',pressed=True,eventSeq=1))); await receive('cast','P1')
            await pc1b.close(); await ws1b.close()
            assert (await receive('cast','P1'))['pressed'] is False
            await receive('player-status','P1')
            status = await info()
            assert status['players']['P1']['reserved'] and not status['players']['P1']['connecting']
            assert status['players']['P2']['connecting']
            try:
                await client.ws_connect(base+f'/ws?room={room}&token={token}&client={owner1}',headers={'Origin':'https://unrelated.example'})
            except WSServerHandshakeError as error: assert error.status == 403
            else: raise AssertionError('Cross-origin signaling accepted')
            print('PASS: invalid and duplicate samples rejected; disconnect releases held button and reserves seat; origin validation')
    finally:
        for task in heartbeats: task.cancel()
        await asyncio.gather(*heartbeats, return_exceptions=True)
        for pc in peers: await pc.close()
        for ws in sockets: await ws.close()
        udp.close(); process.terminate()
        await asyncio.to_thread(process.wait, 5)
        log.close(); temporary.cleanup()
    errors = log_path.read_text(encoding='utf-8')
    assert 'Traceback' not in errors and 'Task exception was never retrieved' not in errors, errors
    print('PASS: no unhandled relay exceptions')


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--lan-ip', required=True)
    asyncio.run(run(parser.parse_args().lan_ip))
