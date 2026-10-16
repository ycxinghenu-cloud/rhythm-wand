"""Local integration test: real WebRTC -> relay -> UDP; public WS must reject poses.
Stop the Unity player first. These loopback timings are not iPhone latency.
"""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent/'vendor'))
import argparse,asyncio,json,socket,time,statistics,uuid
from aiohttp import ClientSession
from aiortc import RTCPeerConnection,RTCSessionDescription,RTCConfiguration
parser=argparse.ArgumentParser()
parser.add_argument('--http-port',type=int,default=8765)
parser.add_argument('--pose-port',type=int,default=5056)
args=parser.parse_args()

async def main():
    udp=socket.socket(socket.AF_INET,socket.SOCK_DGRAM)
    udp.bind(('127.0.0.1',args.pose_port));udp.setblocking(False)
    pc=RTCPeerConnection(RTCConfiguration(iceServers=[]))
    channel=pc.createDataChannel('pose',ordered=False,maxRetransmits=0)
    opened=asyncio.Event();messages=asyncio.Queue()
    channel.on('open',opened.set)
    channel.on('message',lambda raw:messages.put_nowait(json.loads(raw)))
    loop=asyncio.get_running_loop()
    try:
        async with ClientSession() as client:
            async with client.get(f'http://127.0.0.1:{args.http_port}/info') as response:info=await response.json()
            token=info['url'].split('token=')[1]
            async with client.ws_connect(f'http://127.0.0.1:{args.http_port}/ws?token='+token) as ws:
                await pc.setLocalDescription(await pc.createOffer())
                await ws.send_json({'type':'offer','sdp':pc.localDescription.sdp})
                answer=await ws.receive_json(timeout=15)
                assert answer['type']=='answer',answer
                await pc.setRemoteDescription(RTCSessionDescription(sdp=answer['sdp'],type='answer'))
                await asyncio.wait_for(opened.wait(),15)
                delays=[]
                for i in range(10):
                    sent=time.perf_counter();channel.send(json.dumps({'type':'ping','sent':i}))
                    pong=await asyncio.wait_for(messages.get(),2)
                    assert pong=={'type':'pong','sent':i}
                    delays.append((time.perf_counter()-sent)*1000)
                pose=dict(session=str(uuid.uuid4()),seq=1,calibration=0,alpha=10,beta=20,gamma=30)
                channel.send(json.dumps(pose))
                data,_=await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                assert json.loads(data)==pose
                pose.update(seq=2,calibration=1,motion=True,ax=3.5,ay=-2,az=-6)
                await ws.send_json(pose)
                try:
                    await asyncio.wait_for(loop.sock_recvfrom(udp,2048),.2)
                    raise AssertionError('Public WebSocket forwarded gameplay input')
                except asyncio.TimeoutError:pass
                channel.send(json.dumps(pose))
                data,_=await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                assert json.loads(data)==pose
                pose['seq']=3;channel.send(json.dumps(pose))
                data,_=await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                assert json.loads(data)==pose,'WebRTC lost motion fields'
                channel.send(json.dumps(dict(pose,seq=4,ax=float('nan'))))
                channel.send(json.dumps(dict(pose,seq=5,ax=1000)))
                channel.send(json.dumps(dict(pose,seq=6,motion='yes')))
                pose['seq']=1;channel.send(json.dumps(pose))
                channel.send('[]')
                try:
                    await asyncio.wait_for(loop.sock_recvfrom(udp,2048),.15)
                    raise AssertionError('Stale/invalid packet was forwarded')
                except asyncio.TimeoutError:pass
                await ws.close()
                pose['seq']=4;channel.send(json.dumps(pose))
                data,_=await asyncio.wait_for(loop.sock_recvfrom(udp,2048),2)
                assert json.loads(data)==pose,'Signaling loss tore down LAN gameplay'
                print(f'PASS: LAN WebRTC motion, public WS pose rejection, invalid sample rejection, LAN survives signaling close; local RTT median {statistics.median(delays):.2f} ms')
    finally:
        await pc.close();udp.close()

asyncio.run(main())
