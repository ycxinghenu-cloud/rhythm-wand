import vm from 'node:vm';
import fs from 'node:fs';
import assert from 'node:assert/strict';
const elements=new Map(),handlers={};
let now=100,socket,direct,frame,tick,orientationRequests=0,motionRequests=0;
class Socket {
  static OPEN=1;
  constructor(){socket=this;this.readyState=1;this.bufferedAmount=0;this.sent=[];}
  send(raw){this.sent.push(JSON.parse(raw));}
  close(){this.readyState=3;}
}
class Peer {
  constructor(){this.iceGatheringState='complete';}
  createDataChannel(label,options){
    assert.equal(options.ordered,false);assert.equal(options.maxRetransmits,0);
    direct={readyState:'open',bufferedAmount:0,sent:[],send(raw){this.sent.push(JSON.parse(raw));}};return direct;
  }
  async createOffer(){return {type:'offer',sdp:'test'};}
  async setLocalDescription(value){this.localDescription=value;}
  close(){}
}
const context=vm.createContext({
  document:{getElementById(id){if(!elements.has(id))elements.set(id,{});return elements.get(id);},addEventListener(){}},
  window:{addEventListener(name,fn){handlers[name]=fn;}},
  location:{search:'?token=test',protocol:'https:',host:'test'},URLSearchParams,isSecureContext:true,
  DeviceOrientationEvent:{requestPermission(){orientationRequests++;return Promise.resolve('granted');}},
  DeviceMotionEvent:{requestPermission(){motionRequests++;return Promise.resolve('granted');}},
  performance:{now:()=>now},crypto:{randomUUID:()=> 'test-session'},WebSocket:Socket,RTCPeerConnection:Peer,
  requestAnimationFrame(fn){frame=fn;},setInterval(fn){tick=fn;}
});
vm.runInContext(fs.readFileSync(new URL('./web/orientation.mjs',import.meta.url),'utf8'),context);
const pose={alpha:10,beta:20,gamma:30};
const poses=()=>direct.sent.filter(p=>p.session);
const pong=()=>direct.onmessage({data:JSON.stringify({type:'pong',sent:now-1})});
async function start(){await elements.get('start').onclick();socket.onopen();await new Promise(r=>setImmediate(r));direct.onopen();}
await start();assert.equal(orientationRequests,1);assert.equal(motionRequests,1);
handlers.deviceorientation(pose);
assert.equal(poses().length,0,'No motion until a LAN pong proves the connection');
assert.equal(socket.sent.filter(p=>p.session).length,0,'No public pose during negotiation');
pong();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().length,1,'LAN sample sent immediately');
frame(now);assert.equal(poses().length,1,'Rendering cannot repeat a sample');
direct.bufferedAmount=100;now+=17;handlers.deviceorientation(pose);
assert.equal(poses().length,1,'Backpressure drops sample');
direct.bufferedAmount=0;now+=17;handlers.deviceorientation({...pose,alpha:90});
assert.equal(poses().at(-1).alpha,90,'Only latest pose sent');
elements.get('calibrate').onclick();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).calibration,1);
now+=1600;handlers.deviceorientation(pose);
assert.equal(socket.sent.filter(p=>p.session).length,0,'LAN timeout must never fall back to public WS');
const before=poses().length;pong();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().length,before+1,'LAN can recover');
console.log('PASS: verified LAN only, no WS poses, timeout pause/recovery, latest sample and calibration');
now+=17;handlers.devicemotion({acceleration:{x:0,y:.6,z:0}});
assert.equal(poses().at(-1).motion,true);assert.equal(poses().at(-1).ay,.6);
now+=140;handlers.deviceorientation(pose);assert.equal(poses().at(-1).motion,false);
now+=17;handlers.devicemotion({acceleration:null,accelerationIncludingGravity:{x:0,y:9.8,z:0}});
assert.equal(poses().at(-1).motion,false);
now+=17;handlers.devicemotion({acceleration:{x:NaN,y:0,z:0}});assert.equal(poses().at(-1).motion,false);
// Fixed orientation can stop producing events; pure vertical motion still needs to work.
now+=4000;pong();handlers.devicemotion({acceleration:{x:0,y:-.6,z:0}});tick();
assert.equal(poses().at(-1).ay,-.6);assert.equal(poses().at(-1).motion,true);
assert.notEqual(socket.readyState,3,'Fresh motion keeps the input session alive');
socket.readyState=3;socket.onclose();now+=17;handlers.devicemotion({acceleration:{x:0,y:.6,z:0}});
assert.equal(poses().at(-1).ay,.6,'Public signaling loss must not stop a healthy LAN channel');
context.DeviceMotionEvent={requestPermission(){return Promise.resolve('denied');}};
await start();pong();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).motion,false);assert.equal(poses().at(-1).alpha,10);
assert.equal(socket.sent.filter(p=>p.session).length,0);
console.log('PASS: small pure translations, stale/gravity/NaN rejection, permission downgrade and signaling independence');
