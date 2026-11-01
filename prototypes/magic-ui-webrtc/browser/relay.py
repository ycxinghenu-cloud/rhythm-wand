"""Existing magic UI; HTTPS/WSS signaling; LAN-only WebRTC -> legacy Unity UDP.

UI assets and Unity motion mapping are unchanged. Only this process owns P1/P2.
"""
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT/'vendor'))
import asyncio
import io
import ipaddress
import json
import logging
import math
import os
import secrets
import socket
import time
from urllib.parse import urlencode, urlsplit
from aiohttp import web
import qrcode
from aiortc import RTCPeerConnection, RTCSessionDescription, RTCConfiguration
from lan_rtc import configure_lan
from rtc_helpers import lan_answer, split_offer, accept_candidates

PROJECT = ROOT.parent
PUBLIC = PROJECT/'gateway/public'
RUNTIME = Path(os.environ.get('WAND_RUNTIME', str(ROOT/'runtime')))
RUNTIME.mkdir(parents=True, exist_ok=True)
LAN_IP = os.environ.get('WAND_LAN_IP', '')
HTTP_PORT = int(os.environ.get('WAND_HTTP_PORT', '8766'))
POSE_PORT = int(os.environ.get('WAND_POSE_PORT', '5005'))
TOKEN = secrets.token_urlsafe(24)
ROOM = ''.join(secrets.choice('ABCDEFGHJKLMNPQRSTUVWXYZ23456789') for _ in range(5))
if LAN_IP:
    configure_lan(LAN_IP)
logging.basicConfig(level=logging.WARNING)
logging.getLogger('aioice.ice').setLevel(logging.INFO)
udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
udp.bind(('127.0.0.1', 0))
active_connections = {}
seats = {}
sequences = {'P1': 0, 'P2': 0}
last_motion = {}
diagnostics_by_player = {}
connection_lock = asyncio.Lock()
pose_count = 0


def local_only(request):
    if request.remote not in ('127.0.0.1', '::1') or request.host not in (f'127.0.0.1:{HTTP_PORT}', f'localhost:{HTTP_PORT}'):
        raise web.HTTPForbidden(text='Open the UI on the game computer.')


def authenticate(request):
    if request.query.get('token') != TOKEN or request.query.get('room') != ROOM:
        raise web.HTTPForbidden(text='Link expired. Scan the current QR code on the computer.')


def public_url():
    path = RUNTIME/'public-url.txt'
    origin = path.read_text(encoding='utf-8-sig').strip().rstrip('/') if path.exists() else ''
    parsed = urlsplit(origin)
    if parsed.scheme != 'https' or not parsed.hostname or parsed.path or parsed.query or parsed.fragment or parsed.username:
        return None  # Never offer a LAN HTTP fallback to a phone.
    return origin + '/controller.html?' + urlencode({'room': ROOM, 'token': TOKEN})


def lan_available():
    if not LAN_IP:
        return False
    try:
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
            probe.bind((LAN_IP, 0))
        return True
    except OSError:
        return False


def send_unity(player, kind, **fields):
    payload = dict(type=kind, roomId=ROOM, playerId=player,
                   serverTimestamp=int(time.time()*1000), **fields)
    udp.sendto(json.dumps(payload, allow_nan=False).encode(), ('127.0.0.1', POSE_PORT))


async def info(request):
    local_only(request)
    now = time.monotonic()
    players = {}
    for player in ('P1', 'P2'):
        connection = active_connections.get(player)
        players[player] = {'connected': bool(connection and now-last_motion.get(player, 0)<.75),
                           'connecting': bool(connection),
                           'reserved': player in seats and now-seats[player]['lastSeen']<60,
                           'rtc': diagnostics_by_player.get(player, {})}
    return web.json_response(dict(roomId=ROOM, url=public_url(), players=players,
        packets=pose_count, lanAddress=LAN_IP, lanAvailable=lan_available(),
        transport='LAN WebRTC only'), headers={'Cache-Control':'no-store'})


async def qr(request):
    local_only(request)
    url = public_url()
    if not url:
        raise web.HTTPServiceUnavailable(text='HTTPS tunnel is not ready; no HTTP QR is generated.')
    buffer = io.BytesIO()
    qrcode.make(url).save(buffer, format='PNG')
    return web.Response(body=buffer.getvalue(), content_type='image/png', headers={'Cache-Control':'no-store'})


async def host(request):
    local_only(request)
    return web.FileResponse(PUBLIC/'host.html', headers={'Cache-Control':'no-store'})


async def phone(request):
    authenticate(request)
    return web.FileResponse(PUBLIC/'controller.html', headers={'Cache-Control':'no-store'})


async def asset(request):
    name = request.match_info['path']
    # Only controller code and its existing stylesheet are public through the tunnel.
    if name not in ('controller.js', 'motion-transport.mjs', 'styles.css'):
        local_only(request)
    if name == 'motion-transport.mjs':
        path = ROOT/'web'/name
    elif name.startswith('music/'):
        path = (PROJECT/name).resolve()
        if not path.is_relative_to((PROJECT/'music').resolve()) or path.suffix.lower() not in ('.mp3','.jpg'):
            raise web.HTTPNotFound()
    elif name == 'pics/Logo.png':
        path = PROJECT/name
    else:
        path = (PUBLIC/name).resolve()
        if not path.is_relative_to(PUBLIC.resolve()) or path.suffix.lower() not in ('.js','.css','.webm','.mp4','.png','.jpg'):
            raise web.HTTPNotFound()
    if not path.is_file():
        raise web.HTTPNotFound()
    return web.FileResponse(path, headers={'Cache-Control':'no-store'})


def finite(value, limit):
    return type(value) in (int, float) and math.isfinite(value) and abs(value)<=limit


def valid_motion(data):
    if data.get('type') != 'motion' or type(data.get('seq')) is not int or not 0<data['seq']<2147483647:
        return False
    if not all(finite(data.get(k), 360) for k in ('alpha','beta','gamma','screenAngle')):
        return False
    if not finite(data.get('timestamp'), 1e15) or data['timestamp']<0:
        return False
    for key, limit in (('rotationRate',10000),('acceleration',100),('accelerationIncludingGravity',100)):
        vector=data.get(key)
        axes=('alpha','beta','gamma') if key=='rotationRate' else ('x','y','z')
        if not isinstance(vector,dict) or not all(finite(vector.get(axis),limit) for axis in axes):
            return False
    return type(data['acceleration'].get('available')) is bool


async def websocket(request):
    global pose_count
    authenticate(request)
    origin=request.headers.get('Origin')
    if origin and urlsplit(origin).netloc != request.host:
        raise web.HTTPForbidden()
    owner=request.query.get('client','')
    if not 8<=len(owner)<=80:
        raise web.HTTPBadRequest(text='Invalid controller identity.')
    ws=web.WebSocketResponse(heartbeat=10, max_msg_size=65536)
    connection={'ws':ws,'owner':owner,'peer':None,'revoked':False,'pressed':False}
    async with connection_lock:
        now=time.monotonic()
        player=next((p for p,s in seats.items() if s['owner']==owner), None)
        if player is None:
            player=next((p for p in ('P1','P2') if p not in active_connections
                         and (p not in seats or now-seats[p]['lastSeen']>=60)), None)
        if player is None:
            await ws.prepare(request)
            await ws.send_json({'type':'room-full'})
            await ws.close()
            return ws
        old=active_connections.get(player)
        if old:
            old['revoked']=True
            if old['pressed']:
                send_unity(player,'cast',pressed=False)
            if old['peer']:
                await old['peer'].close()
            await old['ws'].close()
        await ws.prepare(request)
        active_connections[player]=connection
        seats[player]={'owner':owner,'lastSeen':now}
        last_motion.pop(player,None)
    await ws.send_json({'type':'welcome','player':player,'roomId':ROOM})
    diagnostics={'signaling':'connected','dataChannel':'not-created','directMessages':0}
    diagnostics_by_player[player]=diagnostics
    peer=None
    candidate_task=None
    candidate_queue=asyncio.Queue(maxsize=64)
    candidate_count=0
    last_direct=time.monotonic()
    last_seq=-1
    last_control=-1

    def receive_motion(data):
        nonlocal last_seq
        global pose_count
        if not valid_motion(data) or data['seq']<=last_seq:
            return
        last_seq=data['seq']
        # Unity's existing receiver rejects decreasing sequence numbers. Keep its
        # sequence increasing across phone reloads/reconnects without altering C#.
        sequences[player]+=1
        send_unity(player,'motion',seq=sequences[player],clientTimestamp=int(data['timestamp']),
            **{k:data[k] for k in ('alpha','beta','gamma','screenAngle','rotationRate',
                                 'acceleration','accelerationIncludingGravity')})
        last_motion[player]=time.monotonic()
        pose_count+=1

    try:
        async for message in ws:
            if connection['revoked']:
                break
            if message.type != web.WSMsgType.TEXT:
                continue
            try:
                data=json.loads(message.data)
            except ValueError:
                continue
            if not isinstance(data,dict):
                continue
            if data.get('type')=='ping':
                await ws.send_json({'type':'pong','sent':data.get('sent')})
            elif data.get('type')=='rtc-diagnostic':
                diagnostics['phone']={k:str(data[k])[:100] for k in ('connection','ice','channel') if k in data}
            elif data.get('type')=='ice-candidate':
                item=data.get('candidate')
                if peer and (item is None or isinstance(item,dict)) and candidate_count<64:
                    candidate_count+=1
                    if not candidate_queue.full():
                        candidate_queue.put_nowait(item)
            elif data.get('type')=='offer':
                if peer or not isinstance(data.get('sdp'),str) or len(data['sdp'])>60000:
                    continue
                if not lan_available():
                    await ws.send_json({'type':'lan-changed'})
                    continue
                peer=RTCPeerConnection(RTCConfiguration(iceServers=[]))
                connection['peer']=peer
                description, initial_candidates=split_offer(data['sdp'])

                @peer.on('connectionstatechange')
                @peer.on('iceconnectionstatechange')
                def connection_changed():
                    if not connection['revoked']:
                        diagnostics.update(connection=peer.connectionState,ice=peer.iceConnectionState)

                @peer.on('datachannel')
                def channel_open(channel):
                    if channel.label not in ('pose','control'):
                        channel.close()
                        return
                    @channel.on('message')
                    def channel_message(raw):
                        nonlocal last_direct, last_control
                        if connection['revoked'] or not isinstance(raw,str) or len(raw)>2048:
                            return
                        try:
                            packet=json.loads(raw)
                        except ValueError:
                            return
                        if not isinstance(packet,dict):
                            return
                        last_direct=time.monotonic()
                        seats[player]['lastSeen']=last_direct
                        diagnostics['directMessages']+=1
                        diagnostics['dataChannel']='open'
                        kind=packet.get('type')
                        if kind=='ping':
                            if channel.readyState=='open':
                                channel.send(json.dumps({'type':'pong','sent':packet.get('sent')}))
                        elif channel.label=='pose':
                            receive_motion(packet)
                        elif channel.label=='control' and kind in ('cast','calibrate'):
                            serial=packet.get('eventSeq')
                            if type(serial) is not int or not last_control<serial<2147483647:
                                return
                            if kind=='cast' and type(packet.get('pressed')) is not bool:
                                return
                            last_control=serial
                            if kind=='calibrate':
                                if time.monotonic()-last_motion.get(player,0)<1:
                                    send_unity(player,'calibrate')
                            else:
                                connection['pressed']=packet['pressed']
                                send_unity(player,'cast',pressed=packet['pressed'])
                try:
                    await peer.setRemoteDescription(RTCSessionDescription(sdp=description,type='offer'))
                    if connection['revoked']:
                        break
                    await peer.setLocalDescription(await peer.createAnswer())
                    if connection['revoked']:
                        break
                    await ws.send_json({'type':'answer','sdp':lan_answer(peer.localDescription.sdp)})
                    for item in initial_candidates[:64]:
                        candidate_queue.put_nowait(item)
                    candidate_count=len(initial_candidates[:64])
                    candidate_task=asyncio.create_task(accept_candidates(peer,candidate_queue,diagnostics))
                except Exception as error:
                    diagnostics['error']=type(error).__name__+': '+str(error)[:160]
                    await peer.close()
                    if not ws.closed:
                        await ws.send_json({'type':'rtc-unavailable'})
            # No motion, calibration, or release forwarding on public WSS.
    finally:
        diagnostics['signaling']='closed'
        while not connection['revoked'] and peer and peer.connectionState=='connected' and time.monotonic()-last_direct<3:
            await asyncio.sleep(.25)
        if candidate_task:
            candidate_task.cancel()
            await asyncio.gather(candidate_task,return_exceptions=True)
        if peer:
            await peer.close()
        if active_connections.get(player) is connection and not connection['revoked']:
            active_connections.pop(player,None)
            seats[player]['lastSeen']=time.monotonic()
            last_motion.pop(player,None)
            if connection['pressed']:
                send_unity(player,'cast',pressed=False)
            send_unity(player,'player-status',connected=False)
    return ws


async def background(app):
    yield
    for connection in list(active_connections.values()):
        connection['revoked']=True
        if connection['peer']:
            await connection['peer'].close()
        await connection['ws'].close()
    udp.close()


app=web.Application(client_max_size=65536)
app.cleanup_ctx.append(background)
app.add_routes([web.get('/info',info),web.get('/qr.png',qr),web.get('/pair',host),
    web.get('/',host),web.get('/host.html',host),web.get('/controller.html',phone),
    web.get('/ws',websocket),web.get('/{path:.*}',asset)])
if __name__=='__main__':
    print(f'Magic UI: http://127.0.0.1:{HTTP_PORT}/',flush=True)
    web.run_app(app,host='127.0.0.1',port=HTTP_PORT,access_log=None)
