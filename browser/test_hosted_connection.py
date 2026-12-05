"""Loopback HTTPS broker + two real LAN WebRTC clients + a disposable UDP game endpoint."""
import argparse
import asyncio
from datetime import datetime, timedelta, timezone
import ipaddress
import io
import json
import os
from pathlib import Path
import socket
import ssl
import subprocess
import sys
import tempfile
from urllib.parse import parse_qs, urlsplit

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
from aiohttp import ClientSession, web
from aiortc import RTCPeerConnection, RTCConfiguration, RTCSessionDescription
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from hosted.server import create_app
from lan_rtc import configure_lan
from test_connection_recovery import unused_port


def local_tls(tmp):
    """Trust this certificate only in the test process and its disposable relay."""
    name = x509.Name([x509.NameAttribute(x509.oid.NameOID.COMMON_NAME, 'Local pairing test')])
    now = datetime.now(timezone.utc)
    key = ec.generate_private_key(ec.SECP256R1())
    cert = (x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(key.public_key())
            .serial_number(x509.random_serial_number()).not_valid_before(now - timedelta(minutes=5))
            .not_valid_after(now + timedelta(hours=1))
            .add_extension(x509.BasicConstraints(ca=True, path_length=0), critical=True)
            .add_extension(x509.SubjectAlternativeName([x509.IPAddress(ipaddress.ip_address('127.0.0.1'))]), False)
            .sign(key, hashes.SHA256()))
    cert_file, key_file = tmp / 'broker.pem', tmp / 'broker-key.pem'
    cert_file.write_bytes(cert.public_bytes(serialization.Encoding.PEM))
    key_file.write_bytes(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                                           serialization.NoEncryption()))
    server = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    server.load_cert_chain(cert_file, key_file)
    return server, ssl.create_default_context(cafile=str(cert_file)), str(cert_file)


async def run(address, tmp, decode_qr, live_origin=None):
    configure_lan(address)
    if live_origin:
        from room_bridge import pairing_origin
        origin = pairing_origin(live_origin)
        client_ssl = ssl.create_default_context()
    else:
        cloud_port = unused_port(socket.SOCK_STREAM)
        origin = f'https://127.0.0.1:{cloud_port}'
        server_ssl, client_ssl, certificate = local_tls(tmp)

    async def serve():
        runner = web.AppRunner(create_app(origin), access_log=None)
        await runner.setup()
        await web.TCPSite(runner, '127.0.0.1', cloud_port, ssl_context=server_ssl).start()
        return runner

    cloud = None if live_origin else await serve()
    udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    udp.bind(('127.0.0.1', 0))
    udp.setblocking(False)
    port = unused_port(socket.SOCK_STREAM)
    base = f'http://127.0.0.1:{port}'
    env = dict(os.environ, WAND_TUNNEL_MODE='hosted', WAND_PAIRING_URL=origin,
               WAND_LAN_IP=address, WAND_HTTP_PORT=str(port), WAND_POSE_PORT=str(udp.getsockname()[1]),
               WAND_ACK_PORT=str(unused_port(socket.SOCK_DGRAM)), WAND_RUNTIME_DIR=str(tmp/'runtime'))
    if not live_origin:
        env['SSL_CERT_FILE'] = certificate
    pcs = []
    log = (tmp/'relay.log').open('w', encoding='utf-8')
    relay = subprocess.Popen([sys.executable, '-u', str(ROOT/'relay.py')], cwd=ROOT, env=env, stdout=log, stderr=log)
    loop = asyncio.get_running_loop()
    try:
        async with ClientSession() as client:
            async def ready(previous=''):
                for _ in range(100):
                    try:
                        async with client.get(base+'/info') as response:
                            info = await response.json()
                            if info['url'] and info['url'] != previous:
                                assert info['tunnel']['mode'] == 'hosted'
                                return info
                    except OSError:
                        pass
                    await asyncio.sleep(.1)
                raise AssertionError('No fresh room from the isolated desktop relay')

            async def join(url):
                entry = urlsplit(url)
                ticket = parse_qs(entry.fragment)['token'][0]
                assert 'token=' not in entry.query
                ws = await client.ws_connect(origin+'/ws?'+entry.query+'&client=test-phone', origin=origin, ssl=client_ssl)
                await ws.send_json({'type':'join', 'token':ticket})
                return ws

            info = await ready()
            channels = {}
            feedback = {}
            async def connect(seat):
                async with client.get(base+'/qr.png?player='+seat) as response:
                    png = await response.read()
                    assert response.status == 200 and png.startswith(b'\x89PNG')
                invitation = info['players'][seat]['url']
                if decode_qr:
                    from PIL import Image
                    import zxingcpp
                    decoded = zxingcpp.read_barcode(Image.open(io.BytesIO(png)).convert('L'))
                    assert decoded and decoded.text == invitation, f'{seat} QR failed independent decoding'
                    invitation = decoded.text
                ws = await join(invitation)
                assert (await ws.receive_json(timeout=3))['type'] == 'joined'
                pc = RTCPeerConnection(RTCConfiguration(iceServers=[]))
                pcs.append(pc)
                channel = pc.createDataChannel('pose', ordered=False, maxRetransmits=0)
                replies = pc.createDataChannel('judgements')
                opened = asyncio.Event()
                replies.on('open', opened.set)
                feedback[seat] = asyncio.Queue()
                replies.on('message', lambda msg: feedback[seat].put_nowait(json.loads(msg)))
                await pc.setLocalDescription(await pc.createOffer())
                await ws.send_json({'type':'offer','sdp':pc.localDescription.sdp})
                answer = await ws.receive_json(timeout=5)
                assert answer['type'] == 'answer' and answer['lanAddress'] == address
                await pc.setRemoteDescription(RTCSessionDescription(answer['sdp'], 'answer'))
                await asyncio.wait_for(opened.wait(),5)
                channels[seat] = channel
                return ws

            phones = [await connect(seat) for seat in ('P1','P2')]
            async def move(seat, seq):
                channels[seat].send(json.dumps(dict(session=seat, seq=seq, calibration=0, alpha=1, beta=2,
                                                    gamma=3, castSequence=seq, castAgeMs=0)))
                raw, endpoint = await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                packet = json.loads(raw)
                assert packet['playerId'] == seat and packet['seq'] == seq and packet['eventId']
                reply = dict(playerId=seat, streamId=packet['streamId'], eventId=packet['eventId'], type='cast-hit')
                await loop.sock_sendto(udp,json.dumps(reply).encode(),endpoint)
                assert await asyncio.wait_for(feedback[seat].get(),1) == {'type':'cast-hit','castSequence':seq}

            await move('P1',1)
            await move('P2',1)
            print('PASS: each HTTPS seat QR, WSS offer/answer, LAN motion and seat-specific hit feedback.')
            if live_origin:
                for ws in phones:
                    await ws.close()
                return
            # Returning to the web menu closes Unity's UDP port while both phones keep sending.
            endpoint = udp.getsockname()
            udp.close()
            for seq in range(2, 6):
                for seat, channel in channels.items():
                    channel.send(json.dumps(dict(session=seat, seq=seq, calibration=0, alpha=1, beta=2, gamma=3)))
            for _ in range(40):
                current = await (await client.get(base+'/info')).json()
                if all(current['players'][seat]['rtc']['directMessages'] >= 5 for seat in channels):
                    break
                await asyncio.sleep(.05)
            else:
                raise AssertionError('Paired phones stopped transmitting while on the menu')
            assert current['relayPid'] == info['relayPid']
            assert all(current['players'][seat]['url'] == info['players'][seat]['url'] for seat in channels)
            udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            udp.bind(endpoint)
            udp.setblocking(False)
            await move('P1',6)
            await move('P2',6)
            print('PASS: both paired phones retained their room, motion and cast feedback across a native game restart.')
            await cloud.cleanup()
            await move('P1',7)
            await move('P2',7)
            for _ in range(50):
                async with client.get(base+'/info') as response:
                    if not (await response.json())['url']:
                        break
                await asyncio.sleep(.1)
            else:
                raise AssertionError('Stale QR still offered')
            cloud = await serve()
            await ready(info['url'])
            stale = await join(info['url'])
            assert (await stale.receive(timeout=2)).data == 4404
            await stale.close()
            await pcs[0].close()
            for _ in range(40):
                async with client.get(base+'/info') as response:
                    if (await response.json())['players']['P1']['rtc'].get('dataChannel')=='closed':
                        break
                await asyncio.sleep(.1)
            else:
                raise AssertionError('Closed P1 pose channel still reported open')
            for ws in phones:
                await ws.close()
            print('PASS: direct control survived lost signaling; old QR withdrawn, new room issued, stale seat rejected.')
    finally:
        for pc in pcs:
            await pc.close()
        udp.close()
        if relay.poll() is None:
            relay.terminate()
        await asyncio.to_thread(relay.wait,5)
        log.close()
        if cloud is not None:
            await cloud.cleanup()
        errors = (tmp/'relay.log').read_text(encoding='utf-8',errors='replace')
        if 'Traceback' in errors:
            raise AssertionError(errors)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--lan-ip', required=True)
    parser.add_argument('--decode-qr', action='store_true', help='Read and use each actual QR via zxing-cpp')
    parser.add_argument('--live-origin', help='Check an already deployed service using a temporary two-player room')
    options = parser.parse_args()
    with tempfile.TemporaryDirectory() as directory:
        asyncio.run(run(options.lan_ip, Path(directory), options.decode_qr, options.live_origin))
