"""Phone WSS -> loopback UDP -> Unity. Public routes serve only the controller."""
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'vendor'))
import asyncio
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
from lan_rtc import configure_lan

RUNTIME = ROOT / 'runtime'
RUNTIME.mkdir(exist_ok=True)
TOKEN = secrets.token_urlsafe(24)
latest_ack = None
last_ack_time = 0
active_ws = None
pose_count = 0
rtc_diagnostics = {}
LAN_IP = os.environ.get('WAND_LAN_IP','')
if LAN_IP:
    configure_lan(LAN_IP)
# Record ICE/mDNS routing failures without logging SDP credentials or phone poses.
logging.basicConfig(level=logging.WARNING)
logging.getLogger('aioice.ice').setLevel(logging.INFO)
udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
udp.bind(('127.0.0.1', 5057))
udp.setblocking(False)

def public_url():
    path = RUNTIME / 'public-url.txt'
    origin = path.read_text().strip() if path.exists() else 'http://127.0.0.1:8765'
    return origin + '/phone?token=' + TOKEN

def local_only(request):
    if request.remote not in ('127.0.0.1','::1') or request.host not in ('127.0.0.1:8765', 'localhost:8765'):
        raise web.HTTPForbidden(text='Open this page on the game computer.')

async def info(request):
    local_only(request)
    live = time.monotonic()-last_ack_time < 2
    return web.json_response({'url':public_url(),'status':'Unity receiving' if live else 'Waiting for Unity Play / phone',
                              'packets':pose_count,'unity':latest_ack,'unityLive':live,
                              'transport':'LAN only / no public motion fallback','lanAddress':LAN_IP,
                              'rtc':rtc_diagnostics},headers={'Cache-Control':'no-store'})

async def qr(request):
    local_only(request)
    buffer=io.BytesIO(); qrcode.make(public_url()).save(buffer,format='PNG')
    return web.Response(body=buffer.getvalue(),content_type='image/png',headers={'Cache-Control':'no-store'})

async def pair(request):
    local_only(request)
    return web.Response(text='''<!doctype html><html lang="zh-CN"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1"><title>律动魔杖 · 手机配对</title>
<style>body{font:18px/1.7 system-ui;background:#0e1420;color:#eff7ff;margin:0;padding:40px 20px}
main{max-width:560px;margin:auto;text-align:center}h1{margin:4px 0 12px;font-size:32px}p{color:#a0b3c6}
.caption,a{color:#64e3d4}.card{background:#172231;border:1px solid #2b3b4c;border-radius:20px;padding:24px}
img{width:min(290px,100%);border:10px solid white;border-radius:12px;box-sizing:border-box}#status{color:#64e3d4}</style>
<main><p class="caption">手机体感游戏</p><h1>连接你的魔杖</h1>
<p>扫码 → 启用传感器 → 校准</p><div class="card"><img src="/qr.png" alt="手机连接二维码">
<p id="status" role="status">等待手机连接</p><a id="link">打开手机控制页</a></div>
<p>先启动电脑端游戏，并让电脑连接手机热点。<br>手机扫码后启用传感器，保持页面在前台。</p></main>
<script>async function update(){try{const d=await(await fetch('/info')).json();document.querySelector('#link').href=d.url;
document.querySelector('#status').textContent=d.unityLive?'动作已连接，可以开始游戏':d.packets>0?'动作已中断，请在手机上重新启用':'等待手机连接';}
catch{document.querySelector('#status').textContent='连接服务未响应，请重新启动连接服务';}}
update();setInterval(update,1000)</script></html>''',content_type='text/html')

async def phone(request):
    if request.query.get('token') != TOKEN: raise web.HTTPForbidden(text='Link expired. Scan the new QR code.')
    return web.FileResponse(ROOT / 'web' / 'phone.html')

async def script(request):
    return web.FileResponse(ROOT / 'web' / 'orientation.mjs',headers={'Cache-Control':'no-store'})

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

async def websocket(request):
    global active_ws,pose_count
    if request.query.get('token') != TOKEN: raise web.HTTPForbidden()
    origin=request.headers.get('Origin')
    if origin and origin.split('://',1)[-1] != request.host:raise web.HTTPForbidden()
    if active_ws is not None:raise web.HTTPConflict(text='One phone at a time. Pause the other phone first.')
    ws=web.WebSocketResponse(heartbeat=10,max_msg_size=65536)
    await ws.prepare(request);active_ws=ws
    rtc_diagnostics.clear()
    rtc_diagnostics.update(signaling='connected',dataChannel='not-created',directMessages=0)
    last_seq=-1;session=None;peer=None;last_direct=0
    def receive_pose(data):
        nonlocal last_seq,session
        global pose_count
        if not validate(data):return
        if session is None:session=data['session']
        if data['session']!=session or data['seq']<=last_seq:return
        last_seq=data['seq']
        packet={k:data[k] for k in ('session','seq','calibration','alpha','beta','gamma')}
        if 'motion' in data:
            packet.update(motion=data['motion'], **{k:data[k] if data['motion'] else 0 for k in ('ax','ay','az')})
        udp.sendto(json.dumps(packet).encode(),('127.0.0.1',5056));pose_count+=1
    try:
        async for message in ws:
            if message.type!=web.WSMsgType.TEXT:continue
            try:data=json.loads(message.data)
            except ValueError:continue
            if not isinstance(data,dict):continue
            if data.get('type')=='rtc-diagnostic':
                rtc_diagnostics['phone']={k:str(data[k])[:120] for k in ('connection','ice','gathering','channel','candidateCount') if k in data}
                continue
            if data.get('type')=='ping':await ws.send_json({'type':'pong','sent':data.get('sent')});continue
            if data.get('type')=='offer':
                if peer is not None or not isinstance(data.get('sdp'),str) or len(data['sdp'])>60000:continue
                # Host candidates only: LAN direct, no third-party STUN/TURN service.
                peer=RTCPeerConnection(RTCConfiguration(iceServers=[]))
                rtc_diagnostics['phoneCandidates']=[line.split()[4:8] for line in data['sdp'].splitlines() if line.startswith('a=candidate:')][:12]
                @peer.on('connectionstatechange')
                @peer.on('iceconnectionstatechange')
                def connection_changed():
                    rtc_diagnostics.update(connection=peer.connectionState,ice=peer.iceConnectionState)
                    print('RTC state: '+json.dumps(rtc_diagnostics),flush=True)
                @peer.on('datachannel')
                def channel_open(channel):
                    rtc_diagnostics['dataChannel']=channel.readyState
                    @channel.on('message')
                    def channel_message(raw):
                        nonlocal last_direct
                        if not isinstance(raw,str) or len(raw)>2048:return
                        try:packet=json.loads(raw)
                        except ValueError:return
                        if not isinstance(packet,dict):return
                        rtc_diagnostics['directMessages']+=1
                        last_direct=time.monotonic()
                        if packet.get('type')=='ping':
                            if channel.readyState=='open':channel.send(json.dumps({'type':'pong','sent':packet.get('sent')}))
                        else:receive_pose(packet)
                try:
                    await peer.setRemoteDescription(RTCSessionDescription(sdp=data['sdp'],type='offer'))
                    ice=peer.sctp.transport.transport
                    rtc_diagnostics['resolvedPhoneCandidates']=[{'address':c.ip,'port':c.port,'type':c.type} for c in ice.getRemoteCandidates()][:12]
                    await peer.setLocalDescription(await peer.createAnswer())
                    answer=lan_answer(peer.localDescription.sdp)
                    rtc_diagnostics['computerCandidates']=[line.split()[4:8] for line in answer.splitlines() if line.startswith('a=candidate:')][:12]
                    await ws.send_json({'type':'answer','sdp':answer,'lanAddress':LAN_IP})
                except Exception as error:
                    rtc_diagnostics['error']=type(error).__name__+': '+str(error)[:200]
                    await peer.close()
                    await ws.send_json({'type':'rtc-unavailable'})
                continue
            # The public WebSocket carries signaling/health only, never gameplay poses.
    finally:
        rtc_diagnostics['signaling']='closed'
        # Loss of public signaling must not tear down an already healthy LAN channel.
        while peer is not None and peer.connectionState=='connected' and time.monotonic()-last_direct<3:
            await asyncio.sleep(.25)
        if peer is not None:await peer.close()
        if active_ws is ws:active_ws=None
    return ws

async def ack_loop():
    global latest_ack,last_ack_time
    loop=asyncio.get_running_loop()
    while True:
        data,peer=await loop.sock_recvfrom(udp,2048)
        if peer!=('127.0.0.1',5056):continue
        try:latest_ack=json.loads(data);last_ack_time=time.monotonic()
        except ValueError:pass

async def background(app):
    task=asyncio.create_task(ack_loop())
    yield
    task.cancel();udp.close()

app=web.Application(client_max_size=2048)
app.cleanup_ctx.append(background)
app.add_routes([web.get('/info',info),web.get('/qr.png',qr),web.get('/pair',pair),
                web.get('/phone',phone),web.get('/orientation.mjs',script),web.get('/ws',websocket)])
if __name__=='__main__':
    print('Pairing: http://127.0.0.1:8765/pair',flush=True)
    web.run_app(app,host='127.0.0.1',port=8765,access_log=None)
