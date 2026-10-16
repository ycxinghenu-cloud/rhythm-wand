"""Run while the relay and exactly one Unity player/Play session are running.
Synthetic poses verify the actual Unity Transform reported by the player;
they do not measure real iPhone precision or motion-to-photon latency.
"""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent/'vendor'))
import asyncio,json,math,uuid
from aiohttp import ClientSession

async def main():
    async with ClientSession() as client:
        async with client.get('http://127.0.0.1:8765/info') as response:info=await response.json()
        phone=info['url']
        origin=phone.split('/phone?',1)[0]
        async with client.get(phone) as response:assert response.status==200
        async with client.get(origin+'/info') as response:assert response.status==403,'private pairing info publicly exposed'
        async with client.get(origin+'/.git/config') as response:assert response.status==404
        wsurl=phone.replace('https://','wss://').replace('/phone?','/ws?')
        async with client.ws_connect(wsurl,origin=origin) as ws:
            session=str(uuid.uuid4())
            s=math.sqrt(.5)
            cases=[(0,0,0,0,(0,0,0,1)),(0,90,0,0,(-s,0,0,s)),
                   (0,0,90,0,(0,-s,0,s)),(90,0,0,0,(0,0,s,s)),
                   (360,0,0,0,(0,0,0,1)),(30,60,-20,1,(0,0,0,1))]
            for seq,(a,b,g,cal,expected) in enumerate(cases):
                await ws.send_json(dict(session=session,seq=seq,alpha=a,beta=b,gamma=g,calibration=cal))
                found=False
                for _ in range(60):
                    await asyncio.sleep(.1)
                    async with client.get('http://127.0.0.1:8765/info') as response:state=await response.json()
                    pose=state.get('unity')
                    if not pose or pose['session']!=session or pose['seq']!=seq:continue
                    dot=abs(sum(pose[k]*v for k,v in zip(('x','y','z','w'),expected)))
                    angle=math.degrees(2*math.acos(min(1,dot)))
                    if angle<1:found=True;break
                assert found,f'Unity Transform failed case {seq}: {state}'
                print(f'PASS pose {seq}: actual Unity rotation error {angle:.3f} degrees',flush=True)
            await ws.send_str('[]')
            await ws.send_json({'type':'ping','sent':123})
            pong=await ws.receive_json(timeout=5)
            assert pong=={'type':'pong','sent':123}
        print('PASS: HTTPS controller, WSS transport, six actual Unity poses, calibration and public-route isolation.')

asyncio.run(main())
