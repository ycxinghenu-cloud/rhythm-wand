const $=id=>document.getElementById(id);
const token=new URLSearchParams(location.search).get('token');
let ws,active=false,last=null,lastSample=0,lastSent=0,seq=0,calibration=0,session;
let peer,channel,lastDirectPong=0;
let motionSample=null,motionPermission=false;
function permissionFor(api){
  if(!api)return Promise.resolve('unavailable');
  try{return typeof api.requestPermission==='function'?Promise.resolve(api.requestPermission()):Promise.resolve('granted');}
  catch{return Promise.resolve('denied');}
}
function directReady(){return channel?.readyState==='open'&&performance.now()-lastDirectPong<1500;}
function stop(message){active=false;ws?.close();ws=null;peer?.close();peer=null;channel=null;lastDirectPong=-Infinity;$('status').textContent=message;}
function pong(data,direct){
  if(data.type!=='pong')return;
  if(direct)lastDirectPong=performance.now();
  if(direct)$('network').textContent=`动作局域网往返 ${Math.round(performance.now()-data.sent)} ms`;
}
async function negotiate(socket){
  if(typeof RTCPeerConnection==='undefined'){$('status').textContent='浏览器不支持局域网动作通道，请使用 Safari；不会改走公网';return;}
  const pc=new RTCPeerConnection({iceServers:[]});peer=pc;
  const dc=pc.createDataChannel('pose',{ordered:false,maxRetransmits:0});channel=dc;
  function reportRTC(){
    if(peer!==pc)return;
    const diagnostic={type:'rtc-diagnostic',connection:pc.connectionState,ice:pc.iceConnectionState,
      gathering:pc.iceGatheringState,channel:dc.readyState,
      candidateCount:(pc.localDescription?.sdp?.match(/^a=candidate:/gm)||[]).length};
    const label=$('diagnostics');
    if(label)label.textContent=`连接诊断：ICE=${diagnostic.ice}；连接=${diagnostic.connection}；通道=${diagnostic.channel}；候选=${diagnostic.candidateCount}`;
    if(ws===socket&&socket.readyState===WebSocket.OPEN)socket.send(JSON.stringify(diagnostic));
  }
  pc.onconnectionstatechange=reportRTC;pc.oniceconnectionstatechange=reportRTC;pc.onicegatheringstatechange=reportRTC;
  dc.addEventListener?.('open',reportRTC);dc.addEventListener?.('close',reportRTC);
  dc.onopen=()=>{if(peer===pc){lastDirectPong=-Infinity;dc.send(JSON.stringify({type:'ping',sent:performance.now()}));}};
  dc.onclose=()=>{if(peer===pc)$('status').textContent='局域网动作通道已断开，请重新启用；未切换到公网';};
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
  }catch{if(peer===pc){pc.close();channel=null;}}
}
$('start').onclick=async()=>{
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
    stop('正在连接电脑…');last=null;motionSample=null;seq=0;lastSent=-Infinity;session=crypto.randomUUID();lastSample=performance.now();
    const socket=new WebSocket(`${location.protocol==='https:'?'wss:':'ws:'}//${location.host}/ws?token=${encodeURIComponent(token)}`);ws=socket;
    socket.onopen=()=>{if(ws!==socket)return;active=true;lastSample=performance.now();$('status').textContent='已连接，等待第一条方向数据；当前姿态将自动校准';negotiate(socket);};
    socket.onmessage=async e=>{
      if(ws!==socket)return;
      try{const data=JSON.parse(e.data);
        if(data.type==='answer'&&peer)await peer.setRemoteDescription({type:'answer',sdp:data.sdp});
        else if(data.type==='rtc-unavailable')$('status').textContent='电脑未能建立局域网通道：连接手机热点后重启服务，并检查防火墙规则';
        else pong(data,false);
      }catch{ $('status').textContent='局域网协商失败，请重新启用；动作不会改走公网'; }
    };
    socket.onerror=()=>{if(ws===socket)$('status').textContent='连接失败，请确认电脑服务运行，且没有另一部手机占用';};
    socket.onclose=()=>{if(ws===socket){
      if(channel?.readyState==='open')$('status').textContent='网页公网连接已断开；已建立的局域网动作通道继续工作';
      else {active=false;$('status').textContent='连接已断开，请重新启用；二维码失效时重新扫码';}
    }};
  }catch(e){$('status').textContent=e.message;}
};
$('calibrate').onclick=()=>{if(!active||!last){$('status').textContent='请先启用并等待传感器';return;}calibration++;motionSample=null;$('status').textContent='已请求校准，请保持当前姿态片刻';};
$('stop').onclick=()=>stop('已暂停');
window.addEventListener('deviceorientation',event=>{
  if(!active||![event.alpha,event.beta,event.gamma].every(Number.isFinite))return;
  const first=last===null;last={alpha:event.alpha,beta:event.beta,gamma:event.gamma};lastSample=performance.now();
  if(first)$('status').textContent='正在同步朝向与挥舞；请轻轻挥动，需要重置时点击校准';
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
  if(performance.now()-Math.max(lastSample,motionSample?.time||0)>3500){stop('没有收到动作数据，请检查动作权限并重新启用');return;}
  if(ws?.readyState===WebSocket.OPEN)ws.send(JSON.stringify({type:'ping',sent:performance.now()}));
  if(channel?.readyState==='open')channel.send(JSON.stringify({type:'ping',sent:performance.now()}));
},500);
document.addEventListener('visibilitychange',()=>{if(document.hidden)stop('已切到后台，返回后请重新启用');});
