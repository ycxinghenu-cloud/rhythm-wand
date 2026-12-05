import vm from 'node:vm';
import fs from 'node:fs';
import assert from 'node:assert/strict';
import {webcrypto} from 'node:crypto';
const elements=new Map(),handlers={};
let now=100,socket,direct,feedback,frame,tick,orientationRequests=0,motionRequests=0;
const vibrations=[];
const timers=new Map(),sockets=[],peers=[];let timerId=0;
async function flush(){await new Promise(r=>setImmediate(r));}
async function retry(){const [id,fn]=timers.entries().next().value;timers.delete(id);fn();await flush();}
class Socket {
  static OPEN=1;
  constructor(url){socket=this;this.url=url;this.readyState=1;this.bufferedAmount=0;this.sent=[];sockets.push(this);}
  send(raw){this.sent.push(JSON.parse(raw));}
  close(){this.readyState=3;}
}
class Peer {
  constructor(){this.iceGatheringState='complete';this.connectionState='new';this.iceConnectionState='new';peers.push(this);}
  createDataChannel(label,options){
    if(label==='judgements'){
      assert.equal(options.ordered,false);assert.equal(options.maxRetransmits,undefined);
      feedback={readyState:'open'};return feedback;
    }
    assert.equal(options.ordered,false);assert.equal(options.maxRetransmits,0);
    direct={readyState:'open',bufferedAmount:0,sent:[],send(raw){this.sent.push(JSON.parse(raw));}};return direct;
  }
  async createOffer(){return {type:'offer',sdp:'test'};}
  async setLocalDescription(value){this.localDescription=value;}
  async setRemoteDescription(value){this.remoteDescription=value;}
  close(){this.connectionState='closed';this.iceConnectionState='closed';}
}
const context=vm.createContext({
  document:{getElementById(id){if(!elements.has(id))elements.set(id,{dataset:{}});return elements.get(id);},addEventListener(name,fn){handlers[name]=fn;}},
  window:{addEventListener(name,fn){handlers[name]=fn;}},
  location:{search:'?token=test&player=P2',protocol:'https:',host:'test'},URLSearchParams,isSecureContext:true,
  DeviceOrientationEvent:{requestPermission(){orientationRequests++;return Promise.resolve('granted');}},
  DeviceMotionEvent:{requestPermission(){motionRequests++;return Promise.resolve('granted');}},
  performance:{now:()=>now},WebSocket:Socket,RTCPeerConnection:Peer,
  navigator:{vibrate(ms){vibrations.push(ms);return true;}},
  requestAnimationFrame(fn){frame=fn;},setInterval(fn){tick=fn;},
  setTimeout(fn){timers.set(++timerId,fn);return timerId;},clearTimeout(id){timers.delete(id);}
});
const phoneScript=fs.readFileSync(new URL('./web/orientation.mjs',import.meta.url),'utf8');
vm.runInContext(phoneScript,context);
const pose={alpha:10,beta:20,gamma:30};
const poses=()=>direct.sent.filter(p=>p.session);
const pong=()=>direct.onmessage({data:JSON.stringify({type:'pong',sent:now-1})});
const state=()=>elements.get('state-card').dataset.state;
assert.equal(state(),'idle');assert.equal(elements.get('calibrate').disabled,true);
assert.equal(elements.get('start').disabled,false,'Page initializes before using a crypto API');
context.isSecureContext=false;
await elements.get('start').onclick();
assert.match(elements.get('status-hint').textContent,/HTTPS/);
assert.equal(elements.get('start').disabled,false);assert.equal(orientationRequests,0);
context.isSecureContext=true;
await elements.get('start').onclick();
assert.match(elements.get('status-hint').textContent,/安全连接标识/);
assert.equal(orientationRequests,0);assert.equal(sockets.length,0);
context.crypto={getRandomValues:bytes=>webcrypto.getRandomValues(bytes)};
async function start(){await elements.get('start').onclick();socket.onopen();await new Promise(r=>setImmediate(r));direct.onopen();}
await start();assert.equal(new URL(socket.url).searchParams.get('player'),'P2');assert.equal(orientationRequests,1);assert.equal(motionRequests,1);
const pageId=new URL(socket.url).searchParams.get('client');
assert.match(pageId,/^[a-f0-9]{32}$/);
handlers.deviceorientation(pose);
tick();assert.equal(state(),'connecting','Public WS and sensors alone cannot show an action connection');
socket.onmessage({data:JSON.stringify({type:'pong',sent:now-1})});tick();
assert.equal(state(),'connecting','A public pong cannot confirm LAN connectivity');
assert.equal(poses().length,0,'No motion until a LAN pong proves the connection');
assert.equal(socket.sent.filter(p=>p.session).length,0,'No public pose during negotiation');
pong();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().length,1,'LAN sample sent immediately');assert.equal(poses()[0].sampleTime,now/1000);
const firstSession=poses()[0].session;
assert.match(firstSession,/^[a-f0-9]{32}$/);assert.notEqual(pageId,firstSession);
frame(now);assert.equal(poses().length,1,'Rendering cannot repeat a sample');
assert.equal(state(),'connected');assert.equal(elements.get('start').hidden,true);assert.equal(elements.get('calibrate').disabled,false);
assert.equal(elements.get('game-screen').hidden,false,'First connection opens the game screen');
elements.get('open-settings').onclick();
assert.equal(elements.get('settings-screen').hidden,false);
assert.equal(elements.get('cast').disabled,true,'Settings must disable the cast control');
const settingsCount=poses().length;elements.get('cast').onclick();
assert.equal(poses().length,settingsCount,'Hidden cast control cannot send while in settings');
elements.get('open-details').onclick();assert.equal(elements.get('details-screen').hidden,false);
elements.get('details-back').onclick();assert.equal(elements.get('settings-screen').hidden,false);
elements.get('open-pause').onclick();elements.get('pause-cancel').onclick();
assert.equal(elements.get('settings-screen').hidden,false);
assert.equal(socket.readyState,1,'Cancelling pause must keep the transport open');
elements.get('back-game').onclick();assert.equal(elements.get('cast').disabled,false);
direct.bufferedAmount=100;now+=17;handlers.deviceorientation(pose);
assert.equal(poses().length,1,'Backpressure drops sample');
direct.bufferedAmount=0;now+=17;handlers.deviceorientation({...pose,alpha:90});
assert.equal(poses().at(-1).alpha,90,'Only latest pose sent');
elements.get('calibrate').onclick();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).calibration,1);
assert.equal(elements.get('calibration-screen').hidden,false);
assert.equal(elements.get('cast').disabled,true);
elements.get('calibration-game').onclick();assert.equal(elements.get('game-screen').hidden,false);
now+=1600;handlers.deviceorientation(pose);
tick();assert.equal(state(),'disconnected','Stale LAN pong must show interruption');
assert.equal(elements.get('calibrate').disabled,true);assert.equal(elements.get('start').hidden,false);
assert.equal(elements.get('game-warning').hidden,false);
assert.equal(elements.get('cast').disabled,true);
assert.equal(socket.sent.filter(p=>p.session).length,0,'LAN timeout must never fall back to public WS');
const before=poses().length;pong();now+=17;handlers.deviceorientation(pose);
tick();assert.equal(state(),'connected','Recovered LAN must restore the connected UI');
assert.equal(elements.get('game-warning').hidden,true);
assert.equal(elements.get('game-screen').hidden,false,'Automatic recovery stays on the game screen');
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
tick();assert.equal(state(),'connected','Public WS loss cannot mislabel healthy LAN as disconnected');
assert.equal(poses().at(-1).ay,.6,'Public signaling loss must not stop a healthy LAN channel');
context.DeviceMotionEvent={requestPermission(){return Promise.resolve('denied');}};
context.crypto=webcrypto;
await start();pong();now+=17;handlers.deviceorientation(pose);
assert.equal(new URL(socket.url).searchParams.get('client'),pageId,'Restart keeps ownership of the player slot');
assert.equal(poses().at(-1).session.length,36,'Native UUID used when available');
assert.notEqual(poses().at(-1).session,firstSession,'A new start gets its own sensor session');
assert.equal(poses().at(-1).motion,false);assert.equal(poses().at(-1).alpha,10);
assert.equal(socket.sent.filter(p=>p.session).length,0);
console.log('PASS: small pure translations, stale/gravity/NaN rejection, permission downgrade and signaling independence');
elements.get('stop').onclick();assert.equal(state(),'paused');assert.equal(elements.get('calibrate').disabled,true);
context.DeviceOrientationEvent={requestPermission(){return Promise.resolve('denied');}};
await elements.get('start').onclick();assert.equal(state(),'denied');assert.equal(elements.get('start').disabled,false);
assert.match(elements.get('status-hint').textContent,/方向权限未开启/);
context.DeviceOrientationEvent={requestPermission(){return Promise.reject(new Error('NotAllowedError'));}};
await elements.get('start').onclick();assert.equal(state(),'denied');
assert.match(elements.get('status-hint').textContent,/允许浏览器访问动作与方向/);
console.log('PASS: HTTPS error, crypto fallback, session identity and actionable permission feedback');
context.DeviceOrientationEvent={requestPermission(){return Promise.resolve('granted');}};
await start();socket.onmessage({data:JSON.stringify({type:'rtc-unavailable'})});
now+=20;handlers.deviceorientation(pose);tick();
assert.equal(state(),'connecting','A failed negotiation should retry without backgrounding');
assert.match(elements.get('status-hint').textContent,/自动重试/);
context.document.hidden=true;handlers.visibilitychange();assert.equal(state(),'paused');
console.log('PASS: honest connection UI, failed LAN, recovery, permissions and background state');

// Foreground recovery uses the existing permission/session and discards the old attempt.
const requests=orientationRequests,oldPeer=peers.at(-1),oldSocket=socket;
context.document.hidden=false;handlers.visibilitychange();socket.onopen();await flush();
assert.equal(orientationRequests,requests,'Foreground recovery must not ask permission again');
assert.notEqual(socket,oldSocket);assert.equal(oldPeer.connectionState,'closed');
direct.onopen();pong();now+=17;handlers.deviceorientation(pose);tick();assert.equal(state(),'connected');
// Browser static orientation events can stop without the network failing.
now+=5000;pong();tick();assert.equal(socket.readyState,1,'No sensor event must not close a healthy connection');
// Late candidates after the SDP offer must still reach the relay.
const candidate={candidate:'candidate:1 1 udp 1 172.20.10.1 50000 typ host',sdpMid:'0',sdpMLineIndex:0};
peers.at(-1).onicecandidate({candidate:{toJSON:()=>candidate}});
assert.deepEqual(socket.sent.at(-1),{type:'ice-candidate',candidate});
// Manual pause must suppress foreground auto-resume.
elements.get('stop').onclick();const pausedCount=sockets.length;
context.document.hidden=true;handlers.visibilitychange();context.document.hidden=false;handlers.visibilitychange();
assert.equal(sockets.length,pausedCount);
// Stalled ICE and socket handshakes retry, with a finite budget.
await start();direct.readyState='connecting';now+=20001;tick();assert.equal(timers.size,1);
const stalledPeer=peers.at(-1),stalledSocket=socket;
await retry();socket.onopen();await flush();
assert.equal(stalledPeer.connectionState,'closed');assert.notEqual(socket,stalledSocket);
const newSocket=socket,offers=socket.sent.length;
stalledSocket.onclose();stalledPeer.onicecandidate({candidate:{toJSON:()=>candidate}});
assert.equal(socket,newSocket);assert.equal(socket.sent.length,offers,'Old candidate must not enter new attempt');
for(let i=0;i<2;i++){direct.readyState='connecting';now+=20001;tick();await retry();socket.onopen();await flush();}
direct.readyState='connecting';now+=20001;tick();assert.equal(state(),'disconnected');assert.equal(timers.size,0);
assert.match(elements.get('status-hint').textContent,/多次尝试/);
// Permission-sheet visibility events must not cancel the first start.
let grant;
context.DeviceOrientationEvent={requestPermission(){return new Promise(resolve=>{grant=resolve;});}};
let motionRequestedDuringGesture=false;
context.DeviceMotionEvent={requestPermission(){motionRequestedDuringGesture=true;return Promise.resolve('granted');}};
const permissionStart=elements.get('start').onclick();
assert.equal(motionRequestedDuringGesture,true,'Both permissions must be requested synchronously in the click gesture');
context.document.hidden=true;handlers.visibilitychange();assert.equal(state(),'authorizing');
grant('granted');await permissionStart;assert.equal(state(),'paused');
context.document.hidden=false;handlers.visibilitychange();socket.onopen();await flush();
direct.onopen();pong();now+=17;handlers.deviceorientation(pose);tick();assert.equal(state(),'connected');
assert.equal(sockets.flatMap(s=>s.sent).filter(p=>p.session).length,0);
console.log('PASS: late candidates, bounded automatic retries, stale callback isolation, permission visibility, foreground resume and manual pause');

context.DeviceOrientationEvent={requestPermission(){return Promise.resolve('granted');}};
await start();
await socket.onmessage({data:JSON.stringify({type:'lan-changed'})});
assert.equal(state(),'disconnected');
assert.match(elements.get('status-hint').textContent,/电脑网络已变更/);
assert.equal(timers.size,0,'A changed LAN needs a desktop restart, not endless old-address retries');
console.log('PASS: explicit network-change recovery instructions');

await start();pong();now+=17;handlers.deviceorientation(pose);tick();
elements.get('back-game').onclick();
assert.equal(elements.get('cast').disabled,false);
const clicksBefore=poses().length;
elements.get('cast').onclick();
assert.equal(poses().length,clicksBefore+1,'A click sends immediately over the existing LAN channel');
const cast=poses().at(-1).castSequence;
assert.ok(cast>0);assert.equal(poses().at(-1).castAgeMs,0);
const receipt=sequence=>({data:JSON.stringify({type:'cast-hit',castSequence:sequence})});
await socket.onmessage(receipt(cast));feedback.onmessage(receipt(cast+1));
assert.deepEqual(vibrations,[],'A tap or an unmatched reply cannot vibrate');
feedback.onmessage(receipt(cast));direct.onmessage(receipt(cast));
assert.deepEqual(vibrations,[30],'A confirmed Cast vibrates only once');
assert.equal(elements.get('cast').dataset.hit,'true');
assert.equal(elements.get('cast-main').textContent,'命中');
now+=17;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).castSequence,cast,'Short redundancy repeats same id, never a new click');
now+=130;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).castSequence,undefined,'A click expires, it cannot stick to future notes');
elements.get('cast').onclick();assert.equal(poses().at(-1).castSequence,cast+1);
elements.get('calibrate').onclick();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).castSequence,undefined,'Calibration clears any pending press');
feedback.onmessage(receipt(cast+1));assert.deepEqual(vibrations,[30]);
assert.equal(elements.get('cast-main').textContent,'释放');
const oldFeedback=feedback;
elements.get('calibration-game').onclick();
elements.get('cast').onclick();context.document.hidden=true;handlers.visibilitychange();
assert.equal(elements.get('cast').disabled,true);
const countBeforeHiddenClick=poses().length;elements.get('cast').onclick();
assert.equal(poses().length,countBeforeHiddenClick,'Hidden page cannot send a press');
context.document.hidden=false;handlers.visibilitychange();socket.onopen();await flush();
direct.onopen();pong();now+=17;handlers.deviceorientation(pose);
assert.equal(poses().at(-1).castSequence,undefined,'Foreground reconnect cannot replay the previous press');
elements.get('cast').onclick();const currentPress=poses().at(-1).castSequence;
oldFeedback.onmessage(receipt(currentPress));feedback.onmessage(receipt(cast+2));
assert.deepEqual(vibrations,[30],'Old peers and presses cannot trigger feedback');
now+=700;feedback.onmessage(receipt(currentPress));assert.deepEqual(vibrations,[30],'Late feedback is discarded');
delete context.navigator.vibrate;
pong();handlers.deviceorientation(pose);tick();
elements.get('cast').onclick();feedback.onmessage(receipt(poses().at(-1).castSequence));
assert.equal(elements.get('cast-main').textContent,'命中','Visual feedback works without vibration');
now+=400;tick();assert.equal(elements.get('cast-main').textContent,'释放');
assert.equal(sockets.flatMap(s=>s.sent).filter(p=>p.castSequence).length,0,'Cast is never sent through public signaling');
console.log('PASS: LAN Cast button, redundant id, expiration, calibration and background replay protection');
console.log('PASS: confirmed Cast feedback, vibration fallback, duplicate and stale confirmations');

function loadRoomInvite(search,hash){
  const page=vm.createContext({...context,location:{...context.location,search,hash},
    DeviceOrientationEvent:{},DeviceMotionEvent:{}});
  vm.runInContext(phoneScript,page);
}
loadRoomInvite('?room=test-room&player=P2','#token=invite-secret');
await elements.get('start').onclick();socket.onopen();
const publicUrl=new URL(socket.url);
assert.equal(publicUrl.searchParams.get('room'),'test-room');
assert.equal(publicUrl.searchParams.get('player'),'P2');
assert.ok(publicUrl.searchParams.get('client'));
assert.ok(!publicUrl.searchParams.has('token'));
assert.deepEqual(socket.sent,[{type:'join',token:'invite-secret'}]);
await socket.onmessage({data:JSON.stringify({type:'joined'})});
assert.ok(socket.sent.some(message=>message.type==='offer'),'Negotiate after room admission');
direct.readyState='connecting';
socket.onclose({code:4404});
assert.match(elements.get('status-hint').textContent,/房间已关闭或过期/);
assert.equal(timers.size,0);
loadRoomInvite('?room=test-room&player=P2&token=query-must-not-authorize','');
assert.ok(elements.get('start').disabled);
assert.match(elements.get('status-hint').textContent,/二维码/);
console.log('PASS: private room invite, signaling admission, expired room and missing credentials');
