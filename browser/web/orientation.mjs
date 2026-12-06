const pairingParams=new URLSearchParams(location.search);
const player=pairingParams.get('player')||'P1';
const room=pairingParams.get('room');
const token=room===null?pairingParams.get('token'):
  new URLSearchParams((location.hash||'').slice(1)).get('token');
const invalidInvite=!token||room===''||!['P1','P2'].includes(player);
const $=id=>document.getElementById(id);
let clientId; // Assigned on first use and kept for page-level reconnects.
let ws,active=false,last=null,lastSample=0,lastSent=0,seq=0,calibration=0,session;
let peer,channel,lastDirectPong=0;
let castSequence=0,castAt=-Infinity;
const pendingCasts=new Map();
let hitVisibleUntil=-Infinity;
let motionSample=null,motionPermission=false;
let wanted=false,retryTimer=null,retries=0,attemptStarted=0,openedAt=0;
const MAX_RETRIES=3,CONNECT_TIMEOUT=20000;
// Presentation state is separate from transport and pose sampling.
let uiStage='idle',uiProblem='',hadDirect=false,permissionPending=false,uiNotice='',noticeUntil=0,lastUiUpdate=-Infinity;
let screen='setup',presentedStage='idle',detailsReturn='setup';
const screens=['setup','game','settings','calibration','details','pause'];
function showScreen(next){
  screen=next;
  for(const name of screens)$(name+'-screen').hidden=name!==next;
  $('cast').disabled=next!=='game'||presentedStage!=='connected';
}
const stateTitles={idle:'等待授权',authorizing:'等待授权',connecting:'正在连接',connected:'动作已连接',disconnected:'连接已中断',paused:'连接已暂停',denied:'权限未开启'};
function present(stage,detail){
  const previous=presentedStage;presentedStage=stage;
  const card=$('state-card');if(card)card.dataset.state=stage;
  if($('status').textContent!==stateTitles[stage])$('status').textContent=stateTitles[stage];
  if($('status-hint').textContent!==detail)$('status-hint').textContent=detail;
  $('start').hidden=stage==='connected';$('start').disabled=permissionPending||invalidInvite;
  $('start-label').textContent=invalidInvite?'请重新扫码':stage==='authorizing'?'请完成权限授权':stage==='idle'||stage==='denied'?'启用传感器并连接':stage==='paused'?'恢复连接':'重新连接';
  $('calibrate').disabled=!(active&&directReady()&&last&&seq>0);
  $('calibration-again').disabled=$('calibrate').disabled;
  $('cast').disabled=stage!=='connected'||screen!=='game';
  const hit=stage==='connected'&&performance.now()<hitVisibleUntil;
  $('cast').dataset.hit=String(hit);
  $('cast-main').textContent=hit?'命中':'释放';
  $('cast-feedback').textContent=hit?'施法命中':'';
  $('stop').disabled=!wanted&&!active&&!ws;
  $('setup-guide').hidden=stage==='connected';
  $('game-status').textContent=player+' · '+stateTitles[stage];
  $('settings-status').textContent=player+' · '+stateTitles[stage];
  $('details-status').textContent=player+' · '+stateTitles[stage];
  $('game-warning').hidden=stage==='connected';
  $('game-warning-text').textContent=detail;
  $('game-reconnect').disabled=permissionPending;
  if(stage==='connected'&&previous!=='connected'&&screen==='setup')showScreen('game');
}
function refreshConnection(){
  if(invalidInvite){present('disconnected','请扫描电脑配对页上对应玩家的二维码，获取完整的连接邀请。');return;}
  if(permissionPending){present('authorizing','请在浏览器弹窗中允许动作与方向访问。');return;}
  if(!active){present(uiStage,uiProblem||(uiStage==='connecting'?'正在联系电脑，请稍候。':'点击下方按钮，允许浏览器使用动作与方向传感器。'));return;}
  if(directReady()&&seq>0){
    hadDirect=true;
    present('connected',performance.now()<noticeUntil?uiNotice:'轻轻转动或挥动手机，观察电脑中的魔杖。请保持本页在前台。');
  }else if(uiStage==='connecting'){
    present('connecting',uiProblem||(directReady()?'等待传感器数据，请轻轻转动手机。':'正在建立手机与电脑的动作连接，请稍候。'));
  }else if(hadDirect||uiProblem){
    present('disconnected',uiProblem||'动作连接暂时中断。请保持本页在前台；未恢复时点击重新连接。');
  }else{
    present('connecting',directReady()?'等待传感器数据，请保持手机控制页在前台。':'正在建立手机与电脑的动作连接，请稍候。等待较久时可展开连接详情。');
  }
}
function newConnectionId(){
  const crypto=globalThis.crypto;
  if(typeof crypto?.randomUUID==='function')return crypto.randomUUID();
  if(typeof crypto?.getRandomValues!=='function')throw Error('此浏览器无法生成安全连接标识，请用 Safari 或 Chrome 重新扫码。');
  const bytes=crypto.getRandomValues(new Uint8Array(16));
  return Array.from(bytes,byte=>byte.toString(16).padStart(2,'0')).join('');
}
function permissionFor(api){
  if(!api)return Promise.resolve('unavailable');
  if(typeof api.requestPermission!=='function')return Promise.resolve('granted');
  try{return Promise.resolve(api.requestPermission()).catch(()=>'denied');}
  catch{return Promise.resolve('denied');}
}
function directReady(){return channel?.readyState==='open'&&performance.now()-lastDirectPong<1500;}
function clearCastFeedback(){
  castAt=-Infinity;
  pendingCasts.clear();
  hitVisibleUntil=-Infinity;
}
// AI辅助：协助将振动与游戏的命中确认关联；只反馈仍有效的按键序号，并消费该确认。
function confirmCast(message){
  if(message?.type!=='cast-hit'||!active||document.hidden||!directReady())return;
  const pressedAt=pendingCasts.get(message.castSequence);
  if(pressedAt===undefined)return;
  pendingCasts.delete(message.castSequence);
  const now=performance.now();
  if(now-pressedAt>650)return;
  hitVisibleUntil=now+320;
  refreshConnection();
  globalThis.navigator?.vibrate?.(30);
}
function closeTransport(){
  clearCastFeedback();
  clearTimeout(retryTimer);retryTimer=null;
  // Invalidate callbacks before close(): old async offers/answers must not affect a new attempt.
  const oldSocket=ws,oldPeer=peer;ws=null;peer=null;channel=null;active=false;
  lastDirectPong=-Infinity;openedAt=0;oldSocket?.close();oldPeer?.close();
}
function stop(message,stage='paused'){
  wanted=false;closeTransport();uiStage=stage;uiProblem=message;hadDirect=false;
  uiNotice='';noticeUntil=0;refreshConnection();
}
// AI辅助：协助处理手机首次连接失败的情况，清理旧通道并限次重试；手动暂停时停止尝试。
function retryConnection(reason,finalHint='多次尝试仍未连通。请检查热点、防火墙或 VPN；修复后点击重新连接。'){
  if(!wanted||document.hidden||retryTimer!==null)return;
  closeTransport();
  if(retries>=MAX_RETRIES){
    stop(finalHint,'disconnected');return;
  }
  retries++;uiStage='connecting';uiProblem=`${reason}，正在自动重试（${retries}/${MAX_RETRIES}）。`;
  refreshConnection();
  retryTimer=setTimeout(()=>{retryTimer=null;if(wanted&&!document.hidden)connect();},1000*2**(retries-1));
}
function pong(data,direct){
  if(data.type!=='pong')return;
  if(direct){lastDirectPong=performance.now();retries=0;uiProblem='';uiStage='connected';}
  if(direct)$('network').textContent=`动作局域网往返 ${Math.round(performance.now()-data.sent)} ms`;
}
async function negotiate(socket){
  if(typeof RTCPeerConnection==='undefined'){uiProblem='浏览器不支持动作连接，请换用支持 WebRTC 的浏览器。';refreshConnection();return;}
  const pc=new RTCPeerConnection({iceServers:[]});peer=pc;
  const dc=pc.createDataChannel('pose',{ordered:false,maxRetransmits:0});channel=dc;
  // AI辅助：命中回执使用独立反馈通道，姿态采样继续通过低延迟动作通道传输。
  const feedback=pc.createDataChannel('judgements',{ordered:false});
  feedback.onmessage=e=>{
    if(peer!==pc)return;
    try{confirmCast(JSON.parse(e.data));}catch{}
  };
  const pending=[];let offerSent=false;
  function signal(candidate){
    if(peer!==pc||ws!==socket||socket.readyState!==WebSocket.OPEN)return;
    const message={type:'ice-candidate',candidate};
    if(offerSent)socket.send(JSON.stringify(message));else pending.push(message);
  }
  pc.onicecandidate=e=>signal(e.candidate?e.candidate.toJSON():null);
  function reportRTC(){
    if(peer!==pc)return;
    const diagnostic={type:'rtc-diagnostic',connection:pc.connectionState,ice:pc.iceConnectionState,
      gathering:pc.iceGatheringState,channel:dc.readyState,
      candidateCount:(pc.localDescription?.sdp?.match(/^a=candidate:/gm)||[]).length};
    const label=$('diagnostics');
    if(label)label.textContent=`连接诊断：ICE=${diagnostic.ice}；连接=${diagnostic.connection}；通道=${diagnostic.channel}；候选=${diagnostic.candidateCount}`;
    if(pc.connectionState==='failed'||pc.iceConnectionState==='failed'){
      retryConnection('动作连接未能建立');return;
    }
    if(ws===socket&&socket.readyState===WebSocket.OPEN)socket.send(JSON.stringify(diagnostic));
  }
  pc.onconnectionstatechange=reportRTC;pc.oniceconnectionstatechange=reportRTC;pc.onicegatheringstatechange=reportRTC;
  dc.addEventListener?.('open',reportRTC);dc.addEventListener?.('close',reportRTC);
  dc.onopen=()=>{if(peer===pc){openedAt=performance.now();lastDirectPong=-Infinity;dc.send(JSON.stringify({type:'ping',sent:performance.now()}));}};
  dc.onclose=()=>{if(peer===pc)retryConnection('动作通道已中断');};
  dc.onmessage=e=>{
    if(peer!==pc)return;
    try{
      const message=JSON.parse(e.data);
      if(message.type==='cast-hit')confirmCast(message);
      else pong(message,true);
    }catch{}
  };
  try{
    await pc.setLocalDescription(await pc.createOffer());
    if(peer!==pc||ws!==socket||socket.readyState!==WebSocket.OPEN)return;
    // Trickle candidates instead of a 3-second snapshot that loses late hotspot candidates.
    // The relay answers before resolving mDNS so the phone can probe the LAN immediately.
    const sdp=pc.localDescription.sdp.split(/\r?\n/).filter(l=>!l.startsWith('a=candidate:')&&l!=='a=end-of-candidates').join('\r\n');
    socket.send(JSON.stringify({type:'offer',sdp}));offerSent=true;
    for(const message of pending)socket.send(JSON.stringify(message));
    reportRTC();
  }catch{if(peer===pc)retryConnection('动作连接协商失败');}
}
function connect(){
  closeTransport();if(!wanted||document.hidden)return;
  active=true;attemptStarted=performance.now();uiStage='connecting';
  if(!retries)uiProblem='';
  const params=new URLSearchParams({client:clientId,player});
  if(room===null)params.set('token',token);
  else params.set('room',room);
  const socket=new WebSocket(`${location.protocol==='https:'?'wss:':'ws:'}//${location.host}/ws?${params}`);ws=socket;
  socket.onopen=()=>{
    if(ws!==socket)return;
    if(room===null)negotiate(socket);
    else socket.send(JSON.stringify({type:'join',token}));
  };
  socket.onmessage=async e=>{
    if(ws!==socket)return;
    const pc=peer;
    try{const data=JSON.parse(e.data);
      if(data.type==='joined'&&room!==null&&!pc)await negotiate(socket);
      else if(data.type==='answer'&&pc)await pc.setRemoteDescription({type:'answer',sdp:data.sdp});
      else if(data.type==='lan-changed')stop('电脑网络已变更，请在电脑重启连接服务并扫描新二维码。','disconnected');
      else if(data.type==='rtc-unavailable')retryConnection('电脑未能完成动作协商');
      else pong(data,false);
    }catch{if(ws===socket&&peer===pc)retryConnection('动作连接协商失败');}
  };
  // onerror is followed by onclose; retry only once. A healthy LAN survives WSS loss.
  socket.onerror=()=>{};
  socket.onclose=event=>{if(ws!==socket)return;
    if(channel?.readyState==='open'){
      $('diagnostics').textContent+='；网页连接已断开，局域网动作通道继续工作';refreshConnection();
    }else if(room!==null&&event?.code===4404){
      stop('这个房间已关闭或过期。请打开电脑配对页，重新扫描当前二维码。','disconnected');
    }else if(room!==null&&(event?.code===4401||event?.code===4403)){
      stop('这个连接邀请已失效。请重新扫描电脑上当前玩家的二维码。','disconnected');
    }else if(room!==null&&event?.code===4409){
      stop('该玩家位置已有手机连接。请先在原手机上暂停连接，或扫描另一位玩家的二维码。','disconnected');
    }else if(room!==null&&event?.code===1013){
      retryConnection('配对服务暂时不可用','配对服务暂时不可用。请确认电脑配对页已就绪，再点击重新连接。');
    }else retryConnection('网页连接中断');
  };
  refreshConnection();
}
$('start').onclick=async()=>{
  if(permissionPending||invalidInvite)return;
  stop('', 'authorizing');
  permissionPending=true;refreshConnection();
  try{
    if(!globalThis.isSecureContext)throw Error('传感器需要安全连接，请用手机浏览器扫描电脑配对页上的 HTTPS 二维码。');
    if(typeof DeviceOrientationEvent==='undefined')throw Error('此设备未提供方向传感器，请使用 iPhone Safari 或安卓 Chrome');
    if(!clientId)clientId=newConnectionId();
    session=newConnectionId();
    // Invoke both permission requests in the button gesture before awaiting either (iOS).
    const [orientation,movement]=await Promise.all([
      permissionFor(DeviceOrientationEvent),
      permissionFor(typeof DeviceMotionEvent==='undefined'?null:DeviceMotionEvent)
    ]);
    if(orientation!=='granted')throw Error('方向权限未开启。请允许浏览器访问动作与方向，然后重新连接。');
    motionPermission=movement==='granted';
    last=null;motionSample=null;seq=0;lastSent=-Infinity;lastSample=performance.now();
    wanted=true;retries=0;
    if(document.hidden){uiStage='paused';uiProblem='返回本页后自动恢复连接。';}else connect();
  }catch(e){
    const message=e?.message||'连接未能启动，请重新扫码后再试。';
    stop(message,message.includes('权限')?'denied':'disconnected');
  }
  finally{permissionPending=false;refreshConnection();}
};
function calibrate(){
  if(!active||!directReady()||!last||seq===0)return;
  calibration++;motionSample=null;clearCastFeedback();uiNotice='已请求校准，请保持当前姿态片刻。';noticeUntil=performance.now()+2500;
  showScreen('calibration');refreshConnection();
}
$('calibrate').onclick=calibrate;
$('calibration-again').onclick=calibrate;
$('open-settings').onclick=()=>showScreen('settings');
$('back-game').onclick=()=>showScreen('game');
$('calibration-back').onclick=()=>showScreen('settings');
$('calibration-game').onclick=()=>showScreen('game');
$('setup-details').onclick=()=>{detailsReturn='setup';showScreen('details');};
$('open-details').onclick=()=>{detailsReturn='settings';showScreen('details');};
$('details-back').onclick=()=>showScreen(detailsReturn==='setup'&&presentedStage==='connected'?'game':detailsReturn);
$('open-pause').onclick=()=>showScreen('pause');
$('pause-back').onclick=$('pause-cancel').onclick=()=>showScreen('settings');
$('game-reconnect').onclick=()=>$('start').onclick();
$('stop').onclick=()=>{stop('准备好后，点击恢复连接。');showScreen('setup');};
window.addEventListener('deviceorientation',event=>{
  if(!active||![event.alpha,event.beta,event.gamma].every(Number.isFinite))return;
  last={alpha:event.alpha,beta:event.beta,gamma:event.gamma};lastSample=performance.now();
  sendPose();
});
window.addEventListener('devicemotion',event=>{
  if(!active||!motionPermission)return;
  const a=event.acceleration;
  // Use gravity-free acceleration only. Including gravity would move a resting wand.
  motionSample=a&&[a.x,a.y,a.z].every(Number.isFinite)?{ax:a.x,ay:a.y,az:a.z,time:performance.now()}:null;
  sendPose();
});
$('cast').onclick=()=>{
  if(screen!=='game'||presentedStage!=='connected'||!active||!directReady()||document.hidden||!last)return;
  castSequence++;castAt=performance.now();
  if(pendingCasts.size>=8)pendingCasts.delete(pendingCasts.keys().next().value);
  pendingCasts.set(castSequence,castAt);
  sendPose(true);
};
function sendPose(force=false){
  const now=performance.now();
  const freshMotion=motionSample&&now-motionSample.time<120;
  // Some browsers suppress unchanged orientation events. A pure up/down move
  // still has fresh motion data and must be sent using the last known orientation.
  if(!active||!last||(now-lastSample>250&&!freshMotion))return;
  // Send on sensor arrival instead of waiting for an animation frame / 30 Hz timer.
  // Drop unsent samples under backpressure; never build a stale motion queue.
  // Strict mode: the public WebSocket is signaling only. Never send motion on it.
  const sender=directReady()?channel:null;
  if(sender&&sender.bufferedAmount===0&&(force||now-lastSent>=8)){
    sender.send(JSON.stringify({...last,...(now-castAt<=120?{castSequence,castAgeMs:now-castAt}:{}),session,seq:++seq,calibration,sampleTime:now/1000,motion:!!freshMotion,
      ax:freshMotion?motionSample.ax:0,ay:freshMotion?motionSample.ay:0,az:freshMotion?motionSample.az:0}));lastSent=now;
  }
}
function frame(now){
  if(now-lastUiUpdate>=200){refreshConnection();lastUiUpdate=now;}
  if(active&&last){
    const fresh=motionSample&&now-motionSample.time<120;
    $('readings').textContent=`α ${last.alpha.toFixed(1)}°\nβ ${last.beta.toFixed(1)}°\nγ ${last.gamma.toFixed(1)}°\n${fresh?`加速度 X/Y/Z: ${motionSample.ax.toFixed(2)} / ${motionSample.ay.toFixed(2)} / ${motionSample.az.toFixed(2)} m/s²`:'挥动输入：仅朝向（无有效加速度）'}`;
  }
  requestAnimationFrame(frame);
}
requestAnimationFrame(frame);
setInterval(()=>{
  if(!active)return;
  $('transport').textContent=directReady()?'动作：局域网直连；网页/协商：公网。不会公网转发动作。':'动作已暂停：等待局域网直连。确认电脑连接手机热点，并允许本项目的防火墙规则。不会回退公网。';
  const now=performance.now();
  if(channel?.readyState==='open'){
    if(now-Math.max(lastDirectPong,openedAt)>5000){retryConnection('局域网连接无响应');return;}
  }else if(now-attemptStarted>CONNECT_TIMEOUT){retryConnection('局域网连接等待超时');return;}
  // Stationary phones and permission dialogs can pause sensors; do not kill a healthy transport.
  if(!last&&now-lastSample>8000)uiProblem='尚未收到方向数据，请轻轻转动手机；必要时检查 Safari 的动作权限。';
  if(ws?.readyState===WebSocket.OPEN)ws.send(JSON.stringify({type:'ping',sent:performance.now()}));
  if(channel?.readyState==='open')channel.send(JSON.stringify({type:'ping',sent:performance.now()}));
  refreshConnection();
},500);
function visibilityChanged(){
  // iOS permission sheets can change visibility. Do not cancel the user's permission gesture.
  if(permissionPending||!wanted)return;
  if(document.hidden){closeTransport();last=null;motionSample=null;uiStage='paused';uiProblem='已暂停动作，返回本页后自动恢复连接。';refreshConnection();}
  else {retries=0;lastSample=performance.now();connect();}
}
document.addEventListener('visibilitychange',visibilityChanged);
window.addEventListener('pagehide',()=>{if(wanted){closeTransport();last=null;motionSample=null;}});
window.addEventListener('pageshow',()=>{if(wanted&&!document.hidden&&!active&&retryTimer===null)visibilityChanged();});
refreshConnection();

if($('player-label'))$('player-label').textContent=player+' · 手机体感控制器';
