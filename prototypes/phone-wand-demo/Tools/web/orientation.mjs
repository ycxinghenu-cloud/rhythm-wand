const $=id=>document.getElementById(id);
const token=new URLSearchParams(location.search).get('token');
let ws,active=false,last=null,lastSample=0,lastSent=0,seq=0,calibration=0,session;
let peer,channel,lastDirectPong=0;
let motionSample=null,motionPermission=false;
// Presentation state is separate from transport and pose sampling.
let uiStage='idle',uiProblem='',hadDirect=false,permissionPending=false,uiNotice='',noticeUntil=0,lastUiUpdate=-Infinity;
const stateTitles={idle:'等待授权',authorizing:'等待授权',connecting:'正在连接',connected:'动作已连接',disconnected:'连接已中断',paused:'连接已暂停',denied:'权限未开启'};
function present(stage,detail){
  const card=$('state-card');if(card)card.dataset.state=stage;
  if($('status').textContent!==stateTitles[stage])$('status').textContent=stateTitles[stage];
  if($('status-hint').textContent!==detail)$('status-hint').textContent=detail;
  $('start').hidden=stage==='connected';$('start').disabled=permissionPending;
  $('start').textContent=stage==='authorizing'?'请完成权限授权':stage==='idle'||stage==='denied'?'启用传感器并连接':stage==='paused'?'恢复连接':'重新连接';
  $('calibrate').disabled=!(active&&directReady()&&last&&seq>0);
  $('calibrate').className=stage==='connected'?'primary':'';
  $('stop').disabled=!active&&!ws;
  $('setup-guide').hidden=stage==='connected';
}
function refreshConnection(){
  if(permissionPending){present('authorizing','请在浏览器弹窗中允许动作与方向访问。');return;}
  if(!active){present(uiStage,uiProblem||(uiStage==='connecting'?'正在联系电脑，请稍候。':'点击下方按钮，允许浏览器使用动作与方向传感器。'));return;}
  if(directReady()&&seq>0){
    hadDirect=true;
    present('connected',performance.now()<noticeUntil?uiNotice:'轻轻转动或挥动手机，观察电脑中的魔杖。请保持本页在前台。');
  }else if(hadDirect||uiProblem){
    present('disconnected',uiProblem||'动作连接暂时中断。请保持本页在前台；未恢复时点击重新连接。');
  }else{
    present('connecting',directReady()?'等待传感器数据，请保持手机控制页在前台。':'正在建立手机与电脑的动作连接，请稍候。等待较久时可展开连接详情。');
  }
}
function permissionFor(api){
  if(!api)return Promise.resolve('unavailable');
  try{return typeof api.requestPermission==='function'?Promise.resolve(api.requestPermission()):Promise.resolve('granted');}
  catch{return Promise.resolve('denied');}
}
function directReady(){return channel?.readyState==='open'&&performance.now()-lastDirectPong<1500;}
function stop(message,stage='paused'){active=false;ws?.close();ws=null;peer?.close();peer=null;channel=null;lastDirectPong=-Infinity;uiStage=stage;uiProblem=message;hadDirect=false;uiNotice='';noticeUntil=0;refreshConnection();}
function pong(data,direct){
  if(data.type!=='pong')return;
  if(direct)lastDirectPong=performance.now();
  if(direct)$('network').textContent=`动作局域网往返 ${Math.round(performance.now()-data.sent)} ms`;
}
async function negotiate(socket){
  if(typeof RTCPeerConnection==='undefined'){uiProblem='浏览器不支持动作连接，请换用支持 WebRTC 的浏览器。';refreshConnection();return;}
  const pc=new RTCPeerConnection({iceServers:[]});peer=pc;
  const dc=pc.createDataChannel('pose',{ordered:false,maxRetransmits:0});channel=dc;
  function reportRTC(){
    if(peer!==pc)return;
    const diagnostic={type:'rtc-diagnostic',connection:pc.connectionState,ice:pc.iceConnectionState,
      gathering:pc.iceGatheringState,channel:dc.readyState,
      candidateCount:(pc.localDescription?.sdp?.match(/^a=candidate:/gm)||[]).length};
    const label=$('diagnostics');
    if(label)label.textContent=`连接诊断：ICE=${diagnostic.ice}；连接=${diagnostic.connection}；通道=${diagnostic.channel}；候选=${diagnostic.candidateCount}`;
    if(pc.connectionState==='failed'||pc.iceConnectionState==='failed'){
      uiProblem='动作连接未能建立，请查看连接详情后重新连接。';refreshConnection();
    }
    if(ws===socket&&socket.readyState===WebSocket.OPEN)socket.send(JSON.stringify(diagnostic));
  }
  pc.onconnectionstatechange=reportRTC;pc.oniceconnectionstatechange=reportRTC;pc.onicegatheringstatechange=reportRTC;
  dc.addEventListener?.('open',reportRTC);dc.addEventListener?.('close',reportRTC);
  dc.onopen=()=>{if(peer===pc){lastDirectPong=-Infinity;dc.send(JSON.stringify({type:'ping',sent:performance.now()}));}};
  dc.onclose=()=>{if(peer===pc){uiProblem='动作连接已中断，请点击重新连接。';refreshConnection();}};
  dc.onmessage=e=>{if(peer!==pc)return;try{pong(JSON.parse(e.data),true);}catch{}};
  try{
    await pc.setLocalDescription(await pc.createOffer());
    if(pc.iceGatheringState!=='complete')await new Promise(resolve=>{
      const timeout=setTimeout(done,3000);
      function done(){clearTimeout(timeout);pc.removeEventListener('icegatheringstatechange',changed);resolve();}
      function changed(){if(pc.iceGatheringState==='complete')done();}
      pc.addEventListener('icegatheringstatechange',changed);
    });
    if(ws===socket&&socket.readyState===WebSocket.OPEN)socket.send(JSON.stringify({type:'offer',sdp:pc.localDescription.sdp}));
    reportRTC();
  }catch{if(peer===pc){pc.close();channel=null;uiProblem='动作连接未能建立，请重新连接或查看连接详情。';refreshConnection();}}
}
$('start').onclick=async()=>{
  permissionPending=true;refreshConnection();
  try{
    if(!isSecureContext)throw Error('iPhone 请通过 HTTPS 扫码地址打开');
    if(typeof DeviceOrientationEvent==='undefined')throw Error('此浏览器不支持方向传感器，请使用 Safari');
    // Invoke both permission requests in the button gesture before awaiting either (iOS).
    const [orientation,movement]=await Promise.allSettled([
      permissionFor(DeviceOrientationEvent),
      permissionFor(typeof DeviceMotionEvent==='undefined'?null:DeviceMotionEvent)
    ]);
    if(orientation.status!=='fulfilled'||orientation.value!=='granted')throw Error('方向权限未允许');
    motionPermission=movement.status==='fulfilled'&&movement.value==='granted';
    stop('', 'connecting');last=null;motionSample=null;seq=0;lastSent=-Infinity;session=crypto.randomUUID();lastSample=performance.now();
    const socket=new WebSocket(`${location.protocol==='https:'?'wss:':'ws:'}//${location.host}/ws?token=${encodeURIComponent(token)}`);ws=socket;
    socket.onopen=()=>{if(ws!==socket)return;active=true;lastSample=performance.now();uiProblem='';refreshConnection();negotiate(socket);};
    socket.onmessage=async e=>{
      if(ws!==socket)return;
      try{const data=JSON.parse(e.data);
        if(data.type==='answer'&&peer)await peer.setRemoteDescription({type:'answer',sdp:data.sdp});
        else if(data.type==='rtc-unavailable'){uiProblem='动作连接未能建立。请确认电脑连接了手机热点，并查看连接详情。';refreshConnection();}
        else pong(data,false);
      }catch{uiProblem='动作连接协商失败，请重新连接。';refreshConnection();}
    };
    socket.onerror=()=>{if(ws===socket){uiStage='disconnected';uiProblem='请确认电脑连接服务正在运行，且没有另一部手机占用。';refreshConnection();}};
    socket.onclose=()=>{if(ws===socket){
      if(channel?.readyState==='open'){$('diagnostics').textContent+='；网页连接已断开，已建立的局域网动作通道继续工作';refreshConnection();}
      else {active=false;uiStage='disconnected';uiProblem='请重新连接；二维码失效时，扫描电脑上的新二维码。';refreshConnection();}
    }};
  }catch(e){uiStage=e.message.includes('权限')?'denied':'disconnected';uiProblem=e.message;}
  finally{permissionPending=false;refreshConnection();}
};
$('calibrate').onclick=()=>{if(!active||!last)return;calibration++;motionSample=null;uiNotice='已请求校准，请保持当前姿态片刻。';noticeUntil=performance.now()+2500;refreshConnection();};
$('stop').onclick=()=>stop('准备好后，点击恢复连接。');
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
function sendPose(){
  const now=performance.now();
  const freshMotion=motionSample&&now-motionSample.time<120;
  // Some browsers suppress unchanged orientation events. A pure up/down move
  // still has fresh motion data and must be sent using the last known orientation.
  if(!active||!last||(now-lastSample>250&&!freshMotion))return;
  // Send on sensor arrival instead of waiting for an animation frame / 30 Hz timer.
  // Drop unsent samples under backpressure; never build a stale motion queue.
  // Strict mode: the public WebSocket is signaling only. Never send motion on it.
  const sender=directReady()?channel:null;
  if(sender&&sender.bufferedAmount===0&&now-lastSent>=8){
    sender.send(JSON.stringify({...last,session,seq:++seq,calibration,motion:!!freshMotion,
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
  if(performance.now()-Math.max(lastSample,motionSample?.time||0)>3500){stop('没有收到动作数据，请检查传感器权限并重新连接。','disconnected');return;}
  if(ws?.readyState===WebSocket.OPEN)ws.send(JSON.stringify({type:'ping',sent:performance.now()}));
  if(channel?.readyState==='open')channel.send(JSON.stringify({type:'ping',sent:performance.now()}));
  refreshConnection();
},500);
document.addEventListener('visibilitychange',()=>{if(document.hidden)stop('已切到后台，返回后请点击恢复连接。');});
refreshConnection();
