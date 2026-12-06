"""HTTPS/WSS pairing; LAN WebRTC motion -> loopback UDP -> Unity."""
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
import asyncio
from contextlib import suppress
import io
import json
import logging
import math
import os
import ipaddress
import secrets
import socket
import time
from aiohttp import web
import qrcode
from aiortc import RTCPeerConnection, RTCSessionDescription, RTCConfiguration
from aiortc.sdp import SessionDescription, candidate_from_sdp
from aioice import ice as aioice_ice, mdns
from lan_rtc import configure_lan
from desktop_routes import register_desktop_routes
from tunnel_manager import TunnelManager
from room_bridge import RoomBridge

RUNTIME = Path(os.environ.get('WAND_RUNTIME_DIR') or ROOT / 'runtime')
TOKEN = secrets.token_urlsafe(24)
STOP_KEY = secrets.token_urlsafe(32)
stop_requested = asyncio.Event()
tunnel_manager = None
room_bridge = None
TUNNEL_MODE = os.getenv('WAND_TUNNEL_MODE', 'off')
TUNNEL_PROTOCOL = os.getenv('WAND_TUNNEL_PROTOCOL', 'http2')
PAIRING_URL = os.getenv('WAND_PAIRING_URL', '')
latest_ack = {}
last_ack_time = {}
active_connections = {}
connection_lock = asyncio.Lock()
pose_count = 0
cast_event_counter = int(time.time()*1000)
rtc_diagnostics = {'P1':{},'P2':{}}
# At most one short-lived retry hint per seat, scoped to the same phone page.
dtls_retry = {}
LAN_IP = os.environ.get('WAND_LAN_IP','')
HTTP_PORT = int(os.environ.get('WAND_HTTP_PORT','8766'))
POSE_PORT = int(os.environ.get('WAND_POSE_PORT','5005'))
ACK_PORT = int(os.environ.get('WAND_ACK_PORT','8767'))
if LAN_IP:
    configure_lan(LAN_IP)
# Record ICE/mDNS routing failures without logging SDP credentials or phone poses.
logging.basicConfig(level=logging.WARNING)
logging.getLogger('aioice.ice').setLevel(logging.INFO)
logging.getLogger('aiortc.rtcdtlstransport').setLevel(logging.DEBUG)
udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
udp.bind(('127.0.0.1', ACK_PORT))
udp.setblocking(False)

def public_url(player='P1'):
    if room_bridge:
        return room_bridge.urls.get(player, '')
    origin = tunnel_manager.public_base if tunnel_manager else ''
    return f'{origin}/phone?token={TOKEN}&player={player}' if origin else ''

def tunnel_status():
    if room_bridge:
        status = room_bridge.status()
    elif TUNNEL_MODE == 'hosted':
        status = dict(state='unavailable', message='固定配对服务地址配置无效，请检查 WAND_PAIRING_URL。',
                      retryInSeconds=0, baseUrl=PAIRING_URL)
    elif tunnel_manager:
        status = tunnel_manager.status()
    elif TUNNEL_MODE == 'off':
        status = dict(state='disabled', message='本次启动仅供电脑本机使用，手机扫码已关闭。', retryInSeconds=0)
    else:
        status = dict(state='unavailable', message='找不到扫码组件。请检查 browser/bin/cloudflared.exe 后重新启动。', retryInSeconds=0)
    return dict(status, mode=TUNNEL_MODE, protocol=TUNNEL_PROTOCOL)

def local_only(request):
    if request.remote not in ('127.0.0.1','::1') or request.host not in (f'127.0.0.1:{HTTP_PORT}', f'localhost:{HTTP_PORT}'):
        raise web.HTTPForbidden(text='Open this page on the game computer.')

def lan_available():
    # Detect Wi-Fi/hotspot changes without silently retaining the previous address.
    try:
        with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as probe:
            probe.bind((LAN_IP,0))
        return bool(LAN_IP)
    except OSError:
        return False

async def info(request):
    local_only(request)
    players={}
    for player in ('P1','P2'):
        live=time.monotonic()-last_ack_time.get(player,0)<2
        players[player]={'url':public_url(player),'unityLive':live,
                         'unity':latest_ack.get(player),'rtc':rtc_diagnostics[player]}
    return web.json_response({'url':players['P1']['url'],'players':players,'packets':pose_count,
        'relayPid':os.getpid(),'tunnel':tunnel_status(),
        'lanAddress':LAN_IP,'lanAvailable':lan_available(),'transport':'LAN WebRTC only'},headers={'Cache-Control':'no-store'})

async def qr(request):
    local_only(request)
    player=request.query.get('player','P1')
    if player not in ('P1','P2'):raise web.HTTPBadRequest()
    url = public_url(player)
    if not url:
        raise web.HTTPServiceUnavailable(text=tunnel_status()['message'], headers={'Cache-Control': 'no-store'})
    buffer=io.BytesIO(); qrcode.make(url).save(buffer,format='PNG')
    return web.Response(body=buffer.getvalue(),content_type='image/png',headers={'Cache-Control':'no-store'})

async def pair(request):
    local_only(request)
    return web.FileResponse(ROOT/'web'/'desktop'/'host.html',headers={'Cache-Control':'no-store'})

# AI辅助：本机停止入口校验请求和停止密钥，由当前中继清理自己管理的连接。
async def stop_runtime(request):
    local_only(request)
    key = request.headers.get('X-Wand-Stop-Key', '')
    if ('Origin' in request.headers or 'CF-Ray' in request.headers or 'X-Forwarded-For' in request.headers
            or not secrets.compare_digest(key.encode('utf-8'), STOP_KEY.encode('ascii'))):
        raise web.HTTPForbidden()
    stop_requested.set()
    return web.json_response({'stopping': True})

async def phone(request):
    if request.query.get('token') != TOKEN: raise web.HTTPForbidden(text='Link expired. Scan the new QR code.')
    return web.FileResponse(ROOT / 'web' / 'phone.html',headers={'Cache-Control':'no-store'})

async def script(request):
    return web.FileResponse(ROOT / 'web' / 'orientation.mjs',
                            headers={'Cache-Control': 'no-store', 'Content-Type': 'text/javascript; charset=utf-8'})

PHONE_ASSETS = {
    'logo.webp': ROOT / 'web' / 'phone-assets' / 'logo.webp',
    'mode-buttons.webp': ROOT / 'web' / 'phone-assets' / 'mode-buttons.webp',
    'mode-buttons-hover.webp': ROOT / 'web' / 'phone-assets' / 'mode-buttons-hover.webp',
    'logo.png': ROOT / 'web' / 'desktop' / 'pics' / 'Logo.png',
    'mode-buttons.png': ROOT / 'web' / 'desktop' / 'images' / 'mode-buttons.png',
    'mode-buttons-hover.png': ROOT / 'web' / 'desktop' / 'images' / 'mode-buttons-hover.png',
}

async def phone_asset(request):
    asset = PHONE_ASSETS.get(request.match_info['name'])
    if asset is None:
        raise web.HTTPNotFound()
    image_type = 'image/webp' if asset.suffix == '.webp' else 'image/png'
    return web.FileResponse(asset, headers={'Cache-Control': 'no-store', 'Content-Type': image_type})

def validate(data):
    if not isinstance(data,dict): return False
    if not isinstance(data.get('session'),str) or not 1<=len(data['session'])<=80:return False
    for key in ('seq','calibration'):
        if type(data.get(key)) is not int or not 0<=data[key]<2147483647:return False
    for key in ('alpha','beta','gamma'):
        n=data.get(key)
        if type(n) not in (int,float) or not math.isfinite(n) or abs(n)>360:return False
    if 'motion' in data and type(data['motion']) is not bool:return False
    if data.get('motion'):
        for key in ('ax','ay','az'):
            n=data.get(key)
            if type(n) not in (int,float) or not math.isfinite(n) or abs(n)>100:return False
    if 'sampleTime' in data and (type(data['sampleTime']) not in (int,float) or not math.isfinite(data['sampleTime']) or data['sampleTime']<0):return False
    if 'castSequence' in data:
        if type(data['castSequence']) is not int or not 0<=data['castSequence']<2147483647:return False
        age=data.get('castAgeMs')
        if type(age) not in (int,float) or not math.isfinite(age) or age<0 or age>120:return False
    return True

def lan_answer(sdp):
    """Advertise only the selected LAN address; never a VPN, public, STUN or TURN candidate."""
    private_ranges=[ipaddress.ip_network(n) for n in ('10.0.0.0/8','172.16.0.0/12','192.168.0.0/16')]
    lines=[]
    candidates=0
    for line in sdp.splitlines():
        if line.startswith('a=candidate:'):
            parts=line.split()
            try:address=ipaddress.ip_address(parts[4])
            except (ValueError,IndexError):continue
            if len(parts)<8 or parts[7]!='host' or not any(address in network for network in private_ranges):continue
            if LAN_IP and str(address)!=LAN_IP:continue
            candidates+=1
        lines.append(line)
    if not candidates:raise ValueError('No LAN candidate: connect the computer to the phone hotspot, then restart.')
    return '\r\n'.join(lines)+'\r\n'

def split_offer(sdp):
    """Answer without waiting for mDNS; resolve both legacy and trickled candidates later."""
    lines=[];candidates=[];mid=None;index=-1;section=[]
    for line in sdp.splitlines():
        if line.startswith('m='):
            index+=1;mid=None;section=[]
        if line.startswith('a=mid:'):
            mid=line[6:]
            for item in section:item['sdpMid']=mid
        if line.startswith('a=candidate:'):
            item={'candidate':line[2:],'sdpMid':mid,'sdpMLineIndex':index}
            candidates.append(item);section.append(item)
        elif line!='a=end-of-candidates':lines.append(line)
    return '\r\n'.join(lines)+'\r\n',candidates


async def accept_candidates(peer,queue,diagnostics):
    # Keep ICE open while the browser receives our answer and probes the selected
    # LAN interface. Some iPhone hotspot mDNS names are unavailable, but incoming
    # authenticated ICE checks can still discover the actual hotspot address.
    deadline=time.monotonic()+20
    while peer.connectionState not in ('closed','failed','connected'):
        remaining=deadline-time.monotonic()
        if remaining<=0:break
        try:item=await asyncio.wait_for(queue.get(),min(remaining,.5))
        except asyncio.TimeoutError:continue
        if item is None:continue # Do not prematurely end discovery after failed mDNS.
        try:
            raw=item.get('candidate','')
            if not isinstance(raw,str) or len(raw)>2048:continue
            candidate=candidate_from_sdp(raw.removeprefix('candidate:'))
            if candidate.type!='host' or candidate.protocol.lower()!='udp':continue
            candidate.sdpMid=item.get('sdpMid')
            candidate.sdpMLineIndex=item.get('sdpMLineIndex')
            if candidate.sdpMid is None and candidate.sdpMLineIndex is None:continue
            if mdns.is_mdns_hostname(candidate.ip):
                # Bound discovery on the selected interface; never consult system DNS.
                resolver=await aioice_ice.get_or_create_mdns_protocol(peer.sctp.transport.transport._connection)
                address=await resolver.resolve(candidate.ip,timeout=1)
                if not address:
                    diagnostics['unresolvedMdns']=diagnostics.get('unresolvedMdns',0)+1
                    continue
                candidate.ip=address
            address=ipaddress.ip_address(candidate.ip)
            if not any(address in ipaddress.ip_network(n) for n in ('10.0.0.0/8','172.16.0.0/12','192.168.0.0/16')):
                diagnostics['ignoredNonLan']=diagnostics.get('ignoredNonLan',0)+1
                continue
            await peer.addIceCandidate(candidate)
            diagnostics['resolvedPhoneCandidates']=[{'address':c.ip,'port':c.port,'type':c.type}
                for c in peer.sctp.transport.transport.getRemoteCandidates()][:12]
        except (ValueError,TypeError,AttributeError,IndexError,AssertionError):
            diagnostics['invalidCandidates']=diagnostics.get('invalidCandidates',0)+1
    if peer.connectionState not in ('closed','failed','connected'):
        await peer.addIceCandidate(None)


async def websocket(request):
    global pose_count
    if TUNNEL_MODE == 'hosted':
        local_only(request)
    if request.query.get('token') != TOKEN: raise web.HTTPForbidden()
    origin=request.headers.get('Origin')
    if origin and origin.split('://',1)[-1] != request.host:raise web.HTTPForbidden()
    player=request.query.get('player','P1')
    if player not in ('P1','P2'):raise web.HTTPBadRequest()
    owner=request.query.get('client','')
    if len(owner)>80:raise web.HTTPBadRequest()
    ws=web.WebSocketResponse(heartbeat=10,max_msg_size=65536)
    connection={'ws':ws,'owner':owner,'peer':None,'revoked':False,
                'pending_casts':{},'pose_channel':None,'feedback_channel':None}
    async with connection_lock:
        old=active_connections.get(player)
        if old is not None:
            # Only the same page may replace its own half-closed connection.
            # An unrelated phone must not evict the current player.
            if not owner or old['owner']!=owner:
                raise web.HTTPConflict(text='This player is in use. Pause that phone or scan the other player QR.')
            old['revoked']=True
            if old['peer'] is not None:await old['peer'].close()
            await old['ws'].close()
        await ws.prepare(request);active_connections[player]=connection
        latest_ack.pop(player,None);last_ack_time.pop(player,None)
    signaling_started = time.monotonic()
    diagnostics=dict(signaling='connected',dataChannel='not-created',directMessages=0,resolvedPhoneCandidates=[])
    rtc_diagnostics[player]=diagnostics
    last_seq=-1;session=None;peer=None;last_direct=0
    last_cast_sequence=0;current_cast_event=0
    stream=secrets.token_hex(12)
    connection['stream']=stream
    candidate_task=None;candidate_queue=asyncio.Queue(maxsize=64);candidate_count=0
    def receive_pose(data):
        nonlocal last_seq,session,last_cast_sequence,current_cast_event
        global pose_count,cast_event_counter
        if connection['revoked'] or not validate(data):return
        if session is None:session=data['session']
        if data['session']!=session or data['seq']<=last_seq:return
        last_seq=data['seq']
        cast_seq=data.get('castSequence',0)
        if cast_seq>last_cast_sequence:
            last_cast_sequence=cast_seq
            cast_event_counter+=1;current_cast_event=cast_event_counter
            pending = connection['pending_casts']
            if len(pending) >= 8:
                del pending[next(iter(pending))]
            pending[current_cast_event] = (cast_seq, time.monotonic())
        packet={'type':'browser-motion','roomId':'WEB','playerId':player,
                'streamId':stream,'seq':data['seq'],'calibrationId':data['calibration'],
                'alpha':data['alpha'],'beta':data['beta'],'gamma':data['gamma'],
                'sampleTime':data.get('sampleTime',time.monotonic()),
                'serverTimestamp':int(time.time()*1000),'ackPort':ACK_PORT,
                'eventId':current_cast_event if cast_seq and cast_seq==last_cast_sequence else 0,
                'castAgeMs':data.get('castAgeMs',0),
                'acceleration':{'available':data.get('motion',False),
                    'x':data.get('ax',0) if data.get('motion') else 0,
                    'y':data.get('ay',0) if data.get('motion') else 0,
                    'z':data.get('az',0) if data.get('motion') else 0}}
        try:
            udp.sendto(json.dumps(packet).encode(),('127.0.0.1',POSE_PORT))
        except (ConnectionResetError, ConnectionRefusedError):
            return  # The native game may be closed while its phone stays paired.
        pose_count+=1
    try:
        async for message in ws:
            if connection['revoked']:break
            if message.type!=web.WSMsgType.TEXT:continue
            try:data=json.loads(message.data)
            except ValueError:continue
            if not isinstance(data,dict):continue
            if data.get('type')=='rtc-diagnostic':
                diagnostics['phone']={k:str(data[k])[:120] for k in ('connection','ice','gathering','channel','candidateCount') if k in data}
                continue
            if data.get('type')=='ping':await ws.send_json({'type':'pong','sent':data.get('sent')});continue
            if data.get('type')=='ice-candidate':
                item=data.get('candidate')
                if peer is not None and (item is None or isinstance(item,dict)) and candidate_count<64:
                    candidate_count+=1
                    if not candidate_queue.full():candidate_queue.put_nowait(item)
                continue
            if data.get('type')=='offer':
                if peer is not None or not isinstance(data.get('sdp'),str) or len(data['sdp'])>60000:continue
                if not lan_available():
                    await ws.send_json({'type':'lan-changed'});continue
                # Host candidates only: LAN direct, no third-party STUN/TURN service.
                peer=RTCPeerConnection(RTCConfiguration(iceServers=[]))
                connection['peer']=peer
                description,initial_candidates=split_offer(data['sdp'])
                @peer.on('connectionstatechange')
                @peer.on('iceconnectionstatechange')
                def connection_changed():
                    if connection['revoked']:return
                    diagnostics.update(connection=peer.connectionState,ice=peer.iceConnectionState)
                    print('RTC state: '+json.dumps(diagnostics),flush=True)
                @peer.on('datachannel')
                def channel_open(channel):
                    if channel.label == 'judgements':
                        connection['feedback_channel'] = channel
                        return
                    if channel.label != 'pose':return
                    connection['pose_channel'] = channel
                    diagnostics['dataChannel']=channel.readyState
                    @channel.on('close')
                    def channel_closed():
                        if connection.get('pose_channel') is channel:
                            diagnostics['dataChannel']='closed'
                    @channel.on('message')
                    def channel_message(raw):
                        nonlocal last_direct
                        if connection['revoked'] or not isinstance(raw,str) or len(raw)>2048:return
                        try:packet=json.loads(raw)
                        except ValueError:return
                        if not isinstance(packet,dict):return
                        diagnostics['directMessages']+=1
                        last_direct=time.monotonic()
                        if packet.get('type')=='ping':
                            if channel.readyState=='open':channel.send(json.dumps({'type':'pong','sent':packet.get('sent')}))
                        else:receive_pose(packet)
                try:
                    await peer.setRemoteDescription(RTCSessionDescription(sdp=description,type='offer'))
                    if connection['revoked']:break
                    if peer.sctp is not None:
                        dtls = peer.sctp.transport
                        hint = dtls_retry.pop(player, None)
                        media = SessionDescription.parse(description).media
                        flexible_role = (len(media) == 1 and media[0].kind == 'application'
                                         and media[0].dtls is not None and media[0].dtls.role == 'auto')
                        if flexible_role:
                            # Prefer a phone-initiated handshake on hotspots. Reverse it
                            # once if this same phone's previous handshake stalled after ICE.
                            retry_from_computer = hint and hint[0] == owner and time.monotonic() < hint[1]
                            dtls._set_role('client' if retry_from_computer else 'server')

                        @dtls.on('statechange')
                        def handshake_changed():
                            if connection['revoked'] or rtc_diagnostics[player] is not diagnostics:
                                return
                            diagnostics.update(dtls=dtls.state, dtlsRole=dtls._role)
                            if (dtls.state == 'connecting' and dtls.transport.state == 'completed'
                                    and flexible_role and dtls._role == 'server' and owner):
                                dtls_retry[player] = (owner, time.monotonic() + 90)
                            elif dtls.state == 'connected':
                                dtls_retry.pop(player, None)
                            print(f'RTC handshake {player}: DTLS {dtls._role} {dtls.state}', flush=True)
                    await peer.setLocalDescription(await peer.createAnswer())
                    if connection['revoked']:break
                    answer=lan_answer(peer.localDescription.sdp)
                    diagnostics['computerCandidates']=[line.split()[4:8] for line in answer.splitlines() if line.startswith('a=candidate:')][:12]
                    await ws.send_json({'type':'answer','sdp':answer,'lanAddress':LAN_IP})
                    for item in initial_candidates[:64]:candidate_queue.put_nowait(item)
                    candidate_count=len(initial_candidates[:64])
                    candidate_task=asyncio.create_task(accept_candidates(peer,candidate_queue,diagnostics))
                except Exception as error:
                    diagnostics['error']=type(error).__name__+': '+str(error)[:200]
                    await peer.close()
                    if not ws.closed:await ws.send_json({'type':'rtc-unavailable'})
                continue
            # The public WebSocket carries signaling/health only, never gameplay poses.
    finally:
        diagnostics['signaling']='closed'
        if peer is not None and peer.sctp is not None:
            transport = peer.sctp.transport
            stats = next(iter(transport._get_stats().values()))
            print(f'RTC signaling closed {player}: elapsed={time.monotonic()-signaling_started:.1f}s '
                  f'wsCode={ws.close_code} ice={peer.iceConnectionState} '
                  f'dtls={transport.state} sctp={peer.sctp.state} '
                  f'transportPacketsOut={stats.packetsSent} transportPacketsIn={stats.packetsReceived} '
                  f'channel={diagnostics["dataChannel"]} messages={diagnostics["directMessages"]}',
                  flush=True)
        # Loss of public signaling must not tear down an already healthy LAN channel.
        while not connection['revoked'] and peer is not None and peer.connectionState=='connected' and time.monotonic()-last_direct<3:
            await asyncio.sleep(.25)
        if candidate_task:
            candidate_task.cancel()
            await asyncio.gather(candidate_task,return_exceptions=True)
        if peer is not None:await peer.close()
        if active_connections.get(player) is connection:
            diagnostics['dataChannel']='closed'
            active_connections.pop(player,None)
            last_ack_time.pop(player,None)
            latest_ack.pop(player,None)
    return ws

async def ack_loop():
    global latest_ack,last_ack_time
    loop=asyncio.get_running_loop()
    while True:
        try:
            data,peer=await loop.sock_recvfrom(udp,2048)
        except (ConnectionResetError, ConnectionRefusedError):
            # Windows can report a previous pose sent between games as a UDP reset here.
            continue
        if peer!=('127.0.0.1',POSE_PORT):continue
        try:
            ack=json.loads(data)
            if not isinstance(ack,dict):continue
            player=ack.get('playerId')
            current=active_connections.get(player)
            if current is None or current['revoked'] or ack.get('streamId')!=current.get('stream'):continue
            # AI辅助：将Unity回执还原为手机按键序号，取出即消费，超时回执丢弃。
            if ack.get('type') == 'cast-hit':
                press = current['pending_casts'].pop(ack.get('eventId'), None)
                if press is None or time.monotonic() - press[1] > .65:continue
                channel = current['feedback_channel']
                if channel is None or channel.readyState != 'open':
                    channel = current['pose_channel']
                if channel is not None and channel.readyState == 'open':
                    channel.send(json.dumps({'type':'cast-hit','castSequence':press[0]}))
                continue
            if ack.get('type')!='browser-ack':continue
            latest_ack[player]=ack;last_ack_time[player]=time.monotonic()
        except (ValueError,TypeError):pass

async def background(app):
    task=asyncio.create_task(ack_loop())
    yield
    task.cancel()
    await asyncio.gather(task,return_exceptions=True)
    udp.close()

async def close_phone_connections(app):
    for connection in list(active_connections.values()):
        connection['revoked']=True
        if connection['peer'] is not None:await connection['peer'].close()
        await connection['ws'].close()

app=web.Application(client_max_size=2048)
app.cleanup_ctx.append(background)
app.on_shutdown.append(close_phone_connections)
app.add_routes([web.get('/info',info),web.get('/qr.png',qr),web.get('/pair',pair),
                web.post('/runtime/stop',stop_runtime),
                web.get('/phone',phone),web.get('/orientation.mjs',script),
                web.get('/phone-assets/{name}',phone_asset),web.get('/ws',websocket)])
register_desktop_routes(app,local_only)

async def main():
    global tunnel_manager, room_bridge
    runner = web.AppRunner(app, access_log=None)
    await runner.setup()
    key_path = RUNTIME / 'relay-stop.key'
    pending_key = key_path.with_suffix(f'.{os.getpid()}.tmp')
    owns_runtime = False
    try:
        await web.TCPSite(runner, '127.0.0.1', HTTP_PORT).start()
        RUNTIME.mkdir(parents=True, exist_ok=True)
        pending_key.write_text(STOP_KEY, encoding='ascii')
        pending_key.replace(key_path)
        owns_runtime = True
        executable = os.environ.get('WAND_TUNNEL_EXE', '')
        if TUNNEL_MODE == 'quick' and executable and Path(executable).is_file():
            tunnel_manager = TunnelManager(executable, f'http://127.0.0.1:{HTTP_PORT}', TUNNEL_PROTOCOL, RUNTIME)
            tunnel_manager.start()
        else:
            # This legacy diagnostic file never determines what the pairing page displays.
            with suppress(OSError):
                (RUNTIME / 'public-url.txt').unlink(missing_ok=True)
            if TUNNEL_MODE == 'hosted':
                try:
                    room_bridge = RoomBridge(PAIRING_URL, HTTP_PORT, TOKEN)
                except ValueError:
                    print('Invalid WAND_PAIRING_URL; desktop gameplay remains available.', flush=True)
                else:
                    room_bridge.start()
        print(f'Pairing: http://127.0.0.1:{HTTP_PORT}/pair', flush=True)
        await stop_requested.wait()
    finally:
        try:
            if room_bridge:
                await room_bridge.close()
            if tunnel_manager:
                await tunnel_manager.close()
        finally:
            pending_key.unlink(missing_ok=True)
            if owns_runtime and key_path.exists() and key_path.read_text(encoding='ascii') == STOP_KEY:
                key_path.unlink(missing_ok=True)
            await runner.cleanup()

if __name__ == '__main__':
    try:
        asyncio.run(main())
    except KeyboardInterrupt:
        pass
