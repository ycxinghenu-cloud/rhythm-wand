// Adapted from rhythm-wand's proven transport. No rendering or public motion fallback.
export function createMotionTransport({onState=()=>{},onPlayer=()=>{}}={}) {
  const query=new URLSearchParams(location.search);
  const token=query.get('token'),room=query.get('room');
  let clientId;
  try { const key='wand-controller:'+token;clientId=sessionStorage.getItem(key)||crypto.randomUUID();sessionStorage.setItem(key,clientId); }
  catch { clientId=crypto.randomUUID(); }
  let ws,peer,pose,control,wanted=false,retryTimer=null,retries=0;
  let attemptStarted=0,openedAt=0,lastPong=-Infinity,player=null,eventSeq=0,wasReady=false;
  let permissionPending=false;
  const MAX_RETRIES=3,CONNECT_TIMEOUT=20000;
  const ready=()=>pose?.readyState==='open'&&control?.readyState==='open'&&performance.now()-lastPong<1500;
  function closeTransport() {
    clearTimeout(retryTimer);retryTimer=null;
    const oldSocket=ws,oldPeer=peer;
    ws=null;peer=null;pose=null;control=null;lastPong=-Infinity;openedAt=0;wasReady=false;
    oldSocket?.close();oldPeer?.close();
  }
  function stop(reason='连接已停止') {
    wanted=false;closeTransport();onState('disconnected',reason);
  }
  function retry(reason) {
    if(!wanted||document.hidden||retryTimer!==null)return;
    closeTransport();
    if(retries>=MAX_RETRIES){stop('连接未成功，请检查同一网络和防火墙，再点中央按钮重试。');return;}
    retries++;onState('connecting',`${reason}，正在重试（${retries}/${MAX_RETRIES}）`);
    retryTimer=setTimeout(()=>{retryTimer=null;if(wanted&&!document.hidden)connect();},1000*2**(retries-1));
  }
  async function negotiate(socket) {
    const pc=new RTCPeerConnection({iceServers:[]});peer=pc;
    const dc=pc.createDataChannel('pose',{ordered:false,maxRetransmits:0});pose=dc;
    // Reliable controls: a lost/reordered release must not leave a spell held down.
    control=pc.createDataChannel('control',{ordered:true});
    const pending=[];let offerSent=false;
    pc.onicecandidate=e=>{
      if(peer!==pc||ws!==socket||socket.readyState!==WebSocket.OPEN)return;
      const message={type:'ice-candidate',candidate:e.candidate?e.candidate.toJSON():null};
      if(offerSent)socket.send(JSON.stringify(message));else pending.push(message);
    };
    function report() {
      if(peer!==pc)return;
      if(pc.connectionState==='failed'||pc.iceConnectionState==='failed'){retry('局域网连接失败');return;}
      if(ws===socket&&socket.readyState===WebSocket.OPEN)
        socket.send(JSON.stringify({type:'rtc-diagnostic',connection:pc.connectionState,ice:pc.iceConnectionState,channel:dc.readyState}));
    }
    pc.onconnectionstatechange=report;pc.oniceconnectionstatechange=report;
    dc.onopen=()=>{if(peer===pc){openedAt=performance.now();dc.send(JSON.stringify({type:'ping',sent:performance.now()}));}};
    dc.onclose=()=>{if(peer===pc)retry('动作通道已中断');};
    control.onclose=()=>{if(peer===pc)retry('按钮通道已中断');};
    dc.onmessage=e=>{
      if(peer!==pc)return;
      try{const data=JSON.parse(e.data);if(data.type==='pong'){
        lastPong=performance.now();retries=0;
        if(ready()&&!wasReady){wasReady=true;onState('connected',`${player} 动作已连接`);}
      }}catch{}
    };
    try {
      await pc.setLocalDescription(await pc.createOffer());
      if(peer!==pc||ws!==socket||socket.readyState!==WebSocket.OPEN)return;
      const sdp=pc.localDescription.sdp.split(/\r?\n/).filter(l=>!l.startsWith('a=candidate:')&&l!=='a=end-of-candidates').join('\r\n');
      socket.send(JSON.stringify({type:'offer',sdp}));offerSent=true;
      for(const message of pending)socket.send(JSON.stringify(message));
    } catch {if(peer===pc)retry('连接协商失败');}
  }
  function connect() {
    closeTransport();if(!wanted||document.hidden)return;
    attemptStarted=performance.now();onState('connecting','正在建立局域网动作连接…');
    const q=new URLSearchParams({token,room,client:clientId});
    const socket=new WebSocket(`${location.protocol==='https:'?'wss:':'ws:'}//${location.host}/ws?${q}`);ws=socket;
    socket.onmessage=async e=>{
      if(ws!==socket)return;
      const current=peer;
      try {
        const data=JSON.parse(e.data);
        if(data.type==='welcome'){player=data.player;onPlayer(player);await negotiate(socket);}
        else if(data.type==='answer'&&current)await current.setRemoteDescription({type:'answer',sdp:data.sdp});
        else if(data.type==='room-full')stop('两名玩家已占用；原手机可重连，关闭后等待60秒可换人。');
        else if(data.type==='lan-changed')stop('电脑网络已改变，请重启连接服务并扫描新二维码。');
        else if(data.type==='rtc-unavailable')retry('电脑未能建立动作连接');
      } catch {if(ws===socket)retry('连接协商失败');}
    };
    socket.onerror=()=>{};
    socket.onclose=()=>{if(ws!==socket)return;if(pose?.readyState!=='open')retry('网页连接中断');};
  }
  function start() {
    if(!isSecureContext)throw Error('请扫描电脑生成的 HTTPS 二维码。');
    if(!token||!room)throw Error('连接地址无效，请重新扫码。');
    if(typeof RTCPeerConnection==='undefined')throw Error('浏览器不支持WebRTC，请使用Safari或Chrome。');
    wanted=true;retries=0;connect();
  }
  const timer=setInterval(()=>{
    if(!wanted||document.hidden||retryTimer!==null||!ws&&!peer)return;
    const now=performance.now();
    if(pose?.readyState==='open') {
      if(now-Math.max(lastPong,openedAt)>5000){retry('局域网连接无响应');return;}
      if(wasReady&&!ready()){wasReady=false;onState('connecting','正在等待局域网响应…');}
      pose.send(JSON.stringify({type:'ping',sent:now}));
    } else if(now-attemptStarted>CONNECT_TIMEOUT){retry('等待局域网直连超时');return;}
    if(ws?.readyState===WebSocket.OPEN)ws.send(JSON.stringify({type:'ping',sent:now}));
  },500);
  function foreground() {
    if(permissionPending||!wanted)return;
    if(document.hidden){closeTransport();onState('paused','动作已暂停，返回本页后自动重连。');}
    else {retries=0;connect();}
  }
  document.addEventListener('visibilitychange',foreground);
  window.addEventListener('pagehide',()=>{if(wanted)closeTransport();});
  window.addEventListener('pageshow',()=>{if(wanted&&!document.hidden&&!peer&&retryTimer===null)foreground();});
  return {
    start,stop,ready,
    setPermissionPending(value){permissionPending=value;},
    sendMotion(packet){if(!ready()||pose.bufferedAmount!==0)return false;pose.send(JSON.stringify(packet));return true;},
    sendControl(type,fields={}) {
      if(!ready()||control.bufferedAmount>8192)return false;
      control.send(JSON.stringify({...fields,type,eventSeq:++eventSeq}));return true;
    },
    destroy(){stop();clearInterval(timer);document.removeEventListener('visibilitychange',foreground);}
  };
}
