"""Isolated real-socket regression. Does not start Unity or stop the user's relay.

Run with --lan-ip set to a current physical LAN IPv4 address. This is not an
iPhone acceptance test: both ends run on the development computer.
"""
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

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
from aiohttp import ClientSession, WSServerHandshakeError
from aiortc import RTCPeerConnection, RTCSessionDescription, RTCConfiguration
from lan_rtc import configure_lan


def unused_port(kind):
    with socket.socket(socket.AF_INET, kind) as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]


async def run(address):
    configure_lan(address)
    http_port = unused_port(socket.SOCK_STREAM)
    udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    udp.bind(('127.0.0.1', 0)); udp.setblocking(False)
    pose_port = udp.getsockname()[1]
    ack_port = unused_port(socket.SOCK_DGRAM)
    runtime = tempfile.TemporaryDirectory()
    env = dict(os.environ, WAND_LAN_IP=address, WAND_HTTP_PORT=str(http_port),
               WAND_POSE_PORT=str(pose_port), WAND_ACK_PORT=str(ack_port),
               WAND_TUNNEL_MODE='off', WAND_RUNTIME_DIR=runtime.name)
    log_path = ROOT / 'runtime' / 'connection-regression.log'
    log_path.parent.mkdir(exist_ok=True)
    log = log_path.open('w', encoding='utf-8')
    # Inject a token only into this isolated test process; no public tunnel is needed.
    token = uuid.uuid4().hex
    test_main = f'import asyncio, relay; relay.TOKEN={token!r}; asyncio.run(relay.main())'
    process = subprocess.Popen([sys.executable, '-u', '-c', test_main],
                               cwd=ROOT, env=env, stdout=log, stderr=log)
    base = f'http://127.0.0.1:{http_port}'
    peers = []; sockets = []
    hit_replies = {}
    owner = str(uuid.uuid4())
    try:
        async with ClientSession() as client:
            for _ in range(50):
                try:
                    async with client.get(base + '/info') as response: info = await response.json()
                    break
                except OSError: await asyncio.sleep(.1)
            else: raise AssertionError('Isolated relay did not start')
            assert info['url'] == '' and info['tunnel']['state'] == 'disabled'
            async def new_ws(who=owner, player='P1'):
                ws = await client.ws_connect(base + f'/ws?token={token}&client={who}&player={player}')
                sockets.append(ws)
                return ws

            async def p1_ice_state():
                async with client.get(base + '/info') as response:
                    return (await response.json())['players']['P1']['rtc']['ice']

            async def handshake(ws, hidden_candidates=False, trickle=False, first_candidate=None,
                                withhold_answer=False, stall_dtls=False, expected_setup='passive',
                                offer_setup='actpass'):
                pc = RTCPeerConnection(RTCConfiguration(iceServers=[])); peers.append(pc)
                dc = pc.createDataChannel('pose', ordered=False, maxRetransmits=0)
                opened = asyncio.Event(); messages = asyncio.Queue()
                feedback = pc.createDataChannel('judgements', ordered=False)
                feedback_open = asyncio.Event()
                feedback.on('open', feedback_open.set)
                hit_replies[dc] = asyncio.Queue()
                feedback.on('message', lambda raw: hit_replies[dc].put_nowait(json.loads(raw)))
                dc.on('open', opened.set)
                dc.on('message', lambda raw: messages.put_nowait(json.loads(raw)))
                await pc.setLocalDescription(await pc.createOffer())
                sdp = pc.localDescription.sdp
                sdp = sdp.replace('a=setup:actpass', 'a=setup:' + offer_setup)
                candidates = []; lines = []
                for line in sdp.splitlines():
                    if line.startswith('a=candidate:'):
                        candidates.append({'candidate':line[2:], 'sdpMid':'0', 'sdpMLineIndex':0})
                        if first_candidate:
                            line = first_candidate
                        elif trickle:
                            continue
                        elif hidden_candidates:
                            parts = line.split(); parts[4] = str(uuid.uuid4()) + '.local'
                            line = ' '.join(parts)
                    if trickle and line == 'a=end-of-candidates': continue
                    lines.append(line)
                log_offset = log_path.stat().st_size
                before = time.monotonic()
                await ws.send_json({'type':'offer','sdp':'\r\n'.join(lines)+'\r\n'})
                answer = await ws.receive_json(timeout=5)
                assert answer['type'] == 'answer', answer
                assert 'a=setup:' + expected_setup in answer['sdp'].splitlines()
                elapsed = time.monotonic()-before
                assert elapsed < 1.5, ('Answer blocked by mDNS', elapsed)
                if first_candidate:
                    # The other local ICE endpoint has different session credentials.
                    # Wait for the desktop to reject it before the real phone sees the answer.
                    port = first_candidate.split()[5]
                    failed = f", {port})) State.IN_PROGRESS -> State.FAILED".encode()
                    with log_path.open('rb') as checks:
                        for _ in range(100):
                            checks.seek(log_offset)
                            if failed in checks.read():
                                break
                            await asyncio.sleep(.03)
                        else:
                            raise AssertionError('First LAN candidate never failed')
                    ice_state = await p1_ice_state()
                    assert ice_state == 'checking', ('First candidate ended negotiation', ice_state)
                if withhold_answer:
                    return
                if trickle:
                    # Later than the SDP, still in the same ICE generation.
                    await asyncio.sleep(.2)
                    for item in candidates: await ws.send_json({'type':'ice-candidate','candidate':item})
                    await ws.send_json({'type':'ice-candidate','candidate':None})
                if stall_dtls:
                    # This test phone performs real ICE, but never starts its DTLS stack.
                    async def skip_handshake(remote_parameters):
                        pass
                    pc.sctp.transport.start = skip_handshake
                await pc.setRemoteDescription(RTCSessionDescription(sdp=answer['sdp'],type='answer'))
                if stall_dtls:
                    for _ in range(100):
                        async with client.get(base + '/info') as response:
                            status = (await response.json())['players']['P1']['rtc']
                        if status.get('dtls') == 'connecting' and status.get('ice') == 'completed':
                            assert status['dataChannel'] == 'not-created'
                            return
                        await asyncio.sleep(.03)
                    raise AssertionError('Did not reproduce ICE completed with DTLS pending')
                await asyncio.wait_for(opened.wait(),5)
                await asyncio.wait_for(feedback_open.wait(),5)
                dc.send(json.dumps({'type':'ping','sent':1}))
                assert await asyncio.wait_for(messages.get(),2) == {'type':'pong','sent':1}
                return dc

            loop = asyncio.get_running_loop()
            def assert_packet(actual, source, player='P1'):
                assert actual['type']=='browser-motion' and actual['roomId']=='WEB'
                assert actual['playerId']==player and actual['streamId']
                assert actual['seq']==source['seq'] and actual['calibrationId']==source['calibration']
                assert [actual[k] for k in ('alpha','beta','gamma')]==[source[k] for k in ('alpha','beta','gamma')]
                assert actual['sampleTime']==source['sampleTime']
                assert actual['acceleration']==dict(available=True,x=.8,y=-.4,z=.2)
                assert actual['ackPort']==ack_port
            async def receive_pose(source, player='P1'):
                raw, addr = await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                actual=json.loads(raw);assert_packet(actual,source,player)
                return actual,addr
            async def no_pose():
                try: await asyncio.wait_for(loop.sock_recvfrom(udp,2048),.2)
                except asyncio.TimeoutError: return
                raise AssertionError('Unexpected pose forwarded')
            pose = dict(session=str(uuid.uuid4()),seq=1,calibration=0,alpha=10,beta=20,gamma=30,
                        sampleTime=1.2,motion=True,ax=.8,ay=-.4,az=.2)
            first = await new_ws()
            dc = await handshake(first, hidden_candidates=True)
            dc.send(json.dumps(pose))
            raw, _ = await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
            assert_packet(json.loads(raw), pose)
            print('PASS: answer before unresolved mDNS; peer-reflexive LAN connection succeeds on first attempt')

            try: await new_ws('different-phone')
            except WSServerHandshakeError as error: assert error.status == 409
            else: raise AssertionError('Different phone evicted player')
            await first.send_json(dict(pose,seq=2))
            try: await asyncio.wait_for(loop.sock_recvfrom(udp,2048),.15)
            except asyncio.TimeoutError: pass
            else: raise AssertionError('Public WebSocket forwarded pose')

            # Close signaling while direct pings are healthy; direct motion must survive.
            await first.close()
            pose['seq'] = 2; dc.send(json.dumps(pose))
            raw, _ = await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
            assert_packet(json.loads(raw), pose)
            # Reconnect the same page immediately, before the old slot's grace period expires.
            second = await new_ws()
            direct2 = await handshake(second, trickle=True)
            pose['seq'] = 3; direct2.send(json.dumps(pose))
            raw, _ = await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
            assert_packet(json.loads(raw), pose)
            print('PASS: WSS loss preserves LAN; same-page takeover; different-phone rejection; trickled candidates; no public poses')

            # The superseded socket's finally must not clear the new active owner.
            await asyncio.sleep(.3)
            try: await new_ws('other-phone')
            except WSServerHandshakeError as error: assert error.status == 409
            else: raise AssertionError('Old finally cleared new session')
            for _ in range(3):
                ws = await new_ws()
                current = await handshake(ws, trickle=True)
                pose['seq'] += 1; current.send(json.dumps(pose))
                raw, _ = await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                assert_packet(json.loads(raw), pose)
            print('PASS: repeated immediate reconnects retain active ownership and deliver fresh poses')
            # P2 connects while P1 remains live; each stream has its own ownership and sequence.
            ws2=await new_ws('phone-two', 'P2')
            channel2=await handshake(ws2,trickle=True)
            pose2=dict(pose,session=str(uuid.uuid4()),seq=1)
            channel2.send(json.dumps(pose2));packet2,addr2=await receive_pose(pose2,'P2')
            pose['seq']+=1;current.send(json.dumps(pose));packet1,addr1=await receive_pose(pose)
            assert packet1['streamId']!=packet2['streamId']
            async def ack(packet,addr):
                await loop.sock_sendto(udp,json.dumps(dict(type='browser-ack',playerId=packet['playerId'],
                    streamId=packet['streamId'],seq=packet['seq'])).encode(),addr)
            await ack(packet1,addr1);await ack(packet2,addr2);await asyncio.sleep(.05)
            async with client.get(base+'/info') as response: status=await response.json()
            assert status['players']['P1']['unityLive'] and status['players']['P2']['unityLive']
            for player in ('P1','P2'):
                async with client.get(base+'/qr.png?player='+player) as response:
                    assert response.status==503
            try: await new_ws('other-phone-two','P2')
            except WSServerHandshakeError as error: assert error.status==409
            else: raise AssertionError('Different phone evicted P2')
            # Replacing P1 must not tear down P2 or retain P1's old Unity acknowledgement.
            replaced=await new_ws();current=await handshake(replaced,trickle=True)
            async with client.get(base+'/info') as response: status=await response.json()
            assert not status['players']['P1']['unityLive'] and status['players']['P2']['unityLive']
            pose2['seq']+=1;channel2.send(json.dumps(pose2));await receive_pose(pose2,'P2')
            print('PASS: two concurrent LAN players without a public QR, independent ownership and Unity acknowledgements')
            pose['seq']+=1;current.send(json.dumps(pose));await receive_pose(pose)
            invalid=[dict(pose),dict(pose,seq=pose['seq']-1),dict(pose,seq=pose['seq']+1,ax=float('nan')),
                     dict(pose,seq=pose['seq']+2,beta=800),dict(pose,seq=pose['seq']+3,sampleTime=-1),
                     dict(pose,seq=pose['seq']+4,session='other-session')]
            for packet in invalid: current.send(json.dumps(packet))
            await no_pose()
            await replaced.send_json(dict(pose,seq=99999));await no_pose()
            pose['seq']+=10;pose['calibration']+=1;current.send(json.dumps(pose));await receive_pose(pose)
            # Cast reuses the LAN data channel; redundant frames retain one event id.
            pose['seq']+=1;click=dict(pose,castSequence=1,castAgeMs=0)
            current.send(json.dumps(click));first_click,_=await receive_pose(click)
            assert first_click['eventId']>0 and first_click['castAgeMs']==0
            pose['seq']+=1;repeat=dict(pose,castSequence=1,castAgeMs=25)
            current.send(json.dumps(repeat));repeat_click,_=await receive_pose(repeat)
            assert repeat_click['eventId']==first_click['eventId']
            pose['seq']+=1;click2=dict(pose,castSequence=2,castAgeMs=0)
            current.send(json.dumps(click2));next_click,_=await receive_pose(click2)
            assert next_click['eventId']>first_click['eventId']
            pose['seq']+=1;current.send(json.dumps(pose));plain,_=await receive_pose(pose)
            assert plain['eventId']==0
            for age in (-1,121,float('nan')):
                current.send(json.dumps(dict(pose,seq=pose['seq']+1,castSequence=3,castAgeMs=age)))
            await no_pose()
            pose2['seq']+=1;click_p2=dict(pose2,castSequence=1,castAgeMs=0)
            channel2.send(json.dumps(click_p2));p2_click,_=await receive_pose(click_p2,'P2')
            assert p2_click['eventId']>next_click['eventId']
            print('PASS: Cast LAN transport, repeat id, separate clicks, expiry and independent P2 presses')
            async def confirm(packet):
                message = {key:packet[key] for key in ('playerId','streamId','eventId')}
                await loop.sock_sendto(udp,json.dumps(dict(message,type='cast-hit')).encode(),('127.0.0.1',ack_port))
            assert hit_replies[current].empty() and hit_replies[channel2].empty()
            await confirm(dict(next_click,streamId=packet1['streamId']))   # P1 before reconnect
            await confirm(dict(next_click,playerId='P2',streamId=p2_click['streamId']))
            await confirm(plain)                                        # a pose without a press
            await confirm(next_click);await confirm(next_click);await confirm(p2_click)
            assert await asyncio.wait_for(hit_replies[current].get(),1)=={'type':'cast-hit','castSequence':2}
            assert await asyncio.wait_for(hit_replies[channel2].get(),1)=={'type':'cast-hit','castSequence':1}
            await asyncio.sleep(.7)
            await confirm(first_click)                                  # expired, even on its original stream
            await asyncio.sleep(.05)
            assert hit_replies[current].empty() and hit_replies[channel2].empty()
            print('PASS: confirmed hits use independent reliable LAN channels; no wrong, stale or duplicate replies')
            async with client.get(base+'/phone?token=wrong') as response: assert response.status==403
            try: await client.ws_connect(base+f'/ws?token={token}&player=P2',headers={'Origin':'https://unrelated.example'})
            except WSServerHandshakeError as error: assert error.status==403
            else: raise AssertionError('Cross-origin signaling accepted')
            async with client.get(base+'/info',headers={'Host':'remote.example'}) as response: assert response.status==403
            print('PASS: calibration forwarding, duplicate/out-of-order/invalid samples blocked, no WSS poses, token/origin/local-only access')

            # A second local endpoint stands in for the phone's unusable advertised address.
            # The real endpoint is never signaled; the relay must learn it from ICE.
            other = RTCPeerConnection(RTCConfiguration(iceServers=[])); peers.append(other)
            other.createDataChannel('pose')
            await other.setLocalDescription(await other.createOffer())
            first_candidate = next(line for line in other.localDescription.sdp.splitlines()
                                   if line.startswith('a=candidate:'))
            hotspot = await handshake(await new_ws(), first_candidate=first_candidate)
            pose['seq'] += 1
            hotspot.send(json.dumps(pose))
            await receive_pose(pose)
            print('PASS: first address rejected, unannounced LAN address then carries ping, pong and a Unity pose')

            trickled = await handshake(await new_ws(), first_candidate=first_candidate, trickle=True)
            pose['seq'] += 1
            trickled.send(json.dumps(pose))
            await receive_pose(pose)
            print('PASS: a later signaled LAN address also succeeds after the first failed check')

            stalled = await new_ws()
            started = time.monotonic()
            await handshake(stalled, first_candidate=first_candidate, withhold_answer=True)
            # aiohttp's client processes WebSocket heartbeat frames while reading.
            # Keep signaling alive for the entire window, as a browser would.
            reader = asyncio.create_task(stalled.receive())
            try:
                while (state := await p1_ice_state()) != 'failed':
                    assert state == 'checking' and time.monotonic() - started < 25, state
                    await asyncio.sleep(.15)
            finally:
                await stalled.close()
                await reader
            elapsed = time.monotonic() - started
            assert 19.5 <= elapsed < 25, ('Unexpected ICE timeout', elapsed)
            await handshake(await new_ws())
            print(f'PASS: failed-only attempt ended after {elapsed:.1f} s; the seat reconnected normally')

            await handshake(await new_ws(), stall_dtls=True)
            recovered = await handshake(await new_ws(), expected_setup='active')
            pose['seq'] += 1
            recovered.send(json.dumps(pose))
            await receive_pose(pose)
            await handshake(await new_ws(), expected_setup='passive')
            await handshake(await new_ws(), offer_setup='passive', expected_setup='active')
            await handshake(await new_ws(), offer_setup='active', expected_setup='passive')
            print('PASS: phone initiates first, desktop initiates a stalled retry, new sessions reset and explicit phone roles are honored')
    finally:
        for pc in peers: await pc.close()
        for ws in sockets: await ws.close()
        udp.close()
        try:
            if process.poll() is None:
                async with ClientSession() as client:
                    key = (Path(runtime.name) / 'relay-stop.key').read_text(encoding='ascii')
                    async with client.post(base+'/runtime/stop', headers={'X-Wand-Stop-Key':key}) as response:
                        assert response.status == 200
                await asyncio.to_thread(process.wait,5)
                assert not (Path(runtime.name) / 'relay-stop.key').exists()
        finally:
            if process.poll() is None:
                process.terminate()
                await asyncio.to_thread(process.wait,5)
            log.close()
            runtime.cleanup()
    errors = log_path.read_text(encoding='utf-8')
    assert 'Traceback' not in errors and 'Task exception was never retrieved' not in errors, errors
    print('PASS: isolated relay log has no unhandled exceptions')


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--lan-ip',required=True)
    asyncio.run(run(parser.parse_args().lan_ip))
