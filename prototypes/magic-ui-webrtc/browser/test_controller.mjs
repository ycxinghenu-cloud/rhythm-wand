// Browser-control regression with mocked browser APIs; not physical-sensor acceptance.
import vm from 'node:vm';
import fs from 'node:fs';
import assert from 'node:assert/strict';
const handlers={},buttonHandlers={},intervals=[],sockets=[],peers=[],storage=new Map();
const status={textContent:'',hidden:true},button={addEventListener:(name,fn)=>buttonHandlers[name]=fn};
let now=100,orientationRequests=0,motionRequests=0;
class Socket {
  static OPEN=1;
  constructor(url){this.url=url;this.sent=[];this.readyState=1;sockets.push(this);}
  send(raw){this.sent.push(JSON.parse(raw));}
  close(){this.readyState=3;}
}
class Peer {
  constructor(configuration){assert.equal(configuration.iceServers.length,0);this.channels={};peers.push(this);}
  createDataChannel(label,options){
    if(label==='pose'){assert.equal(options.ordered,false);assert.equal(options.maxRetransmits,0);}
    else {assert.equal(label,'control');assert.equal(options.ordered,true);assert.equal(options.maxRetransmits,undefined);}
    return this.channels[label]={readyState:'open',bufferedAmount:0,sent:[],send(raw){this.sent.push(JSON.parse(raw));}};
  }
  async createOffer(){return {type:'offer',sdp:'v=0\r\na=candidate:123 1 udp 123 10.0.0.2 1234 typ host\r\na=end-of-candidates\r\n'};}
  async setLocalDescription(value){this.localDescription=value;}
  async setRemoteDescription(value){this.remoteDescription=value;}
  close(){this.connectionState='closed';for(const channel of Object.values(this.channels))channel.readyState='closed';}
}
const context=vm.createContext({
  document:{hidden:false,querySelector:id=>id==='#status'?status:button,addEventListener:(name,fn)=>handlers[name]=fn,removeEventListener(){}},
  window:{addEventListener:(name,fn)=>handlers[name]=fn,orientation:0},
  location:{search:'?token=test-token&room=ABCDE',protocol:'https:',host:'test.example'},URLSearchParams,isSecureContext:true,
  sessionStorage:{getItem:key=>storage.get(key),setItem:(key,value)=>storage.set(key,value)},
  DeviceOrientationEvent:{requestPermission(){orientationRequests++;return Promise.resolve('granted');}},
  DeviceMotionEvent:{requestPermission(){motionRequests++;return Promise.resolve('granted');}},
  navigator:{userAgent:'iPhone Safari'},screen:{orientation:{angle:0}},
  performance:{now:()=>now},crypto:{randomUUID:()=> 'test-client-identity'},WebSocket:Socket,RTCPeerConnection:Peer,
  setInterval(fn,delay){intervals.push({fn,delay});return intervals.length;},clearInterval(){},
  setTimeout,clearTimeout,Date,console
});
vm.runInContext(fs.readFileSync(new URL('./web/motion-transport.mjs',import.meta.url),'utf8').replace('export function','function'),context);
vm.runInContext(fs.readFileSync(new URL('../gateway/public/controller.js',import.meta.url),'utf8').replace(/^import .*;$/m,''),context);
const sample=()=>intervals.find(x=>x.delay<20).fn();
const heartbeat=()=>intervals.find(x=>x.delay===500).fn();
const flush=()=>new Promise(resolve=>setImmediate(resolve));
const socket=()=>sockets.at(-1),peer=()=>peers.at(-1),pose=()=>peer().channels.pose,control=()=>peer().channels.control;
const pong=()=>pose().onmessage({data:JSON.stringify({type:'pong',sent:now})});
const orient=()=>handlers.deviceorientation({alpha:10,beta:20,gamma:30});
const motion=()=>handlers.devicemotion({rotationRate:{alpha:1,beta:2,gamma:3},acceleration:{x:.8,y:-.4,z:.2},accelerationIncludingGravity:{x:.8,y:9.4,z:.2}});
async function connect(){await socket().onmessage({data:JSON.stringify({type:'welcome',player:'P1'})});await flush();pose().onopen();}
assert.match(status.textContent,/点击中央按钮/);
buttonHandlers.pointerdown({preventDefault(){}});
assert.equal(orientationRequests,1);assert.equal(motionRequests,1,'Both permissions requested in the synchronous user gesture');
await flush();await connect();orient();motion();sample();
assert.equal(pose().sent.filter(x=>x.type==='motion').length,0,'Do not transmit until LAN round trip succeeds');
pong();sample();
assert.equal(pose().sent.at(-1).type,'motion');assert.equal(pose().sent.at(-1).acceleration.y,-.4);
assert.equal(socket().sent.some(x=>['motion','cast','calibrate'].includes(x.type)),false);
assert.ok(!socket().sent.find(x=>x.type==='offer').sdp.includes('a=candidate:'),'Candidates must be trickled');
pose().bufferedAmount=100;const count=pose().sent.length;sample();assert.equal(pose().sent.length,count,'No queued poses');pose().bufferedAmount=0;
buttonHandlers.pointerdown({preventDefault(){}});buttonHandlers.pointerup();
assert.equal(control().sent.at(-2).pressed,true);assert.equal(control().sent.at(-1).pressed,false);
now+=2600;pong();orient();motion();sample();
assert.equal(control().sent.filter(x=>x.type==='calibrate').length,1,'Preserve original initial calibration');
const identity=new URL(socket().url).searchParams.get('client');
const oldPeer=peer();context.document.hidden=true;handlers.visibilitychange();assert.equal(oldPeer.connectionState,'closed');
context.document.hidden=false;handlers.visibilitychange();await connect();pong();orient();motion();sample();
assert.equal(new URL(socket().url).searchParams.get('client'),identity,'Foreground reconnect keeps assigned seat identity');
assert.equal(control().sent.filter(x=>x.type==='calibrate').length,0,'Network reconnect cannot silently change the gameplay origin');
socket().close();socket().onclose();now+=17;pong();orient();motion();sample();
assert.equal(pose().sent.at(-1).type,'motion','Signaling loss must leave healthy direct transport alive');
const before=pose().sent.filter(x=>x.type==='motion').length;
now+=300;sample();assert.equal(pose().sent.filter(x=>x.type==='motion').length,before,'Stale sensor readings cannot be replayed as new motion');
now+=20;pong();motion();sample();assert.equal(pose().sent.at(-1).acceleration.y,-.4,'Pure translation can use the latest valid orientation');
now+=1600;heartbeat();assert.match(status.textContent,/等待局域网/);
assert.equal(sockets.some(s=>s.sent.some(x=>['motion','cast','calibrate'].includes(x.type))),false);
console.log('PASS: iOS gesture permissions, two direct channels, initial calibration, P1 identity across foreground reconnect, no false calibration, sensor freshness/backpressure, WSS independence');
