import {initSongLibrary} from './song-library.js';
import {initMapLibrary} from './map-library.js';
import {pairingNotice, qrDisplay, watchPairing} from './pair-state.mjs';
const $=id=>document.getElementById(id);
const resultStorageKey='RhythmWand.latestResult';
const pendingPrefix='RhythmWand.pendingResult.';
const hedwigTrialId="Hedwig's Theme - Wide Swing Trial";
function chartTitle(id){ return id===hedwigTrialId?'海德薇 · 大幅挥动测试（28秒）':id; }
let mode='dual',song="Hedwig's Theme",scene='GreatHall',player='P1',lastInfo=null,busy=false,launchError='';
let stopPairing, userNavigated=false;
let historyRows=[],historySort='date',historyDescending=true,savePending=Promise.resolve(true),lastResult=null;
let resultRetained=false, historyNotice='';
let libraryPurpose='play',historySong='',historyExtras=[],navigationVersion=0;
const exitKey='RhythmWand.lastExitedInstance';
const exitAtLoad=storedExit();
let desktopInstance, exitNotice=null, exited=false, exitChannel;
let returnSocket=null, returnRetry, returnKey=history.state?.wandReturnKey;
const updateQr=qrDisplay($('qr'),$('qr-frame'));
const library=initSongLibrary({onCancel:()=>show('menu'),onSelect:()=>{
  if(libraryPurpose==='history'){
    historySong=library.getSelectedSongId();
    $('history-song-title').textContent=chartTitle(historySong);
    historySort='date';historyDescending=true;renderHistory();show('history');
  }else{
    song=library.getSelectedSongId();show('map');mapLibrary.open();
  }
}});
const mapLibrary=initMapLibrary({
  onCancel:()=>openLibrary('play'),
  onSelect:()=>{scene=mapLibrary.getSelectedScene();enterRoom();}
});
function show(id){
  navigationVersion++;
  if(stopPairing){stopPairing();stopPairing=null;}
  for(const name of ['menu','library','map','room','results','history'])$(name).hidden=name!==id;
}
function openLibrary(purpose){
  libraryPurpose=purpose;show('library');
  library.open({history:purpose==='history',extraSongs:purpose==='history'?historyExtras:[]});
}
function readResult(json){
  try{
    const data=JSON.parse(json);
    if(typeof (data?.songId||data?.title)!=='string' || !Array.isArray(data.players) ||
       data.players.length<1 || data.players.length>2)return null;
    const valid=data.players.every(item=>item && ['number','string'].includes(typeof item.score) &&
      String(item.score).trim()!=='' && Number.isFinite(Number(String(item.score).replace(/,/g,''))));
    return valid?data:null;
  }catch{return null;}
}
function escapeHtml(value){
  return String(value??'—').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
}
function resultCompletion(item){
  if(item.completion!=null && item.completion!==''){
    const text=String(item.completion);
    return text.endsWith('%')?text:text+'%';
  }
  const score=Number(String(item.score).replace(/,/g,''));
  const total=Number(String(item.totalScore??'').replace(/,/g,''));
  return Number.isFinite(total)&&total>0?(100*score/total).toFixed(2)+'%':'—';
}
// AI辅助：浏览器按局标识合并暂存结果；缺少标识时，用字段顺序固定的内容作键。
function resultKey(result){
  if(result.resultId) return 'id:'+result.resultId;
  // Older builds lack a round ID. Give equivalent legacy payloads one cache entry.
  return 'legacy:'+JSON.stringify(result,(_,value)=>
    value && typeof value==='object' && !Array.isArray(value)
      ? Object.fromEntries(Object.keys(value).sort().map(key=>[key,value[key]])) : value);
}
function browserResults(pendingOnly=false){
  const results=new Map();
  function include(result){ if(result) results.set(resultKey(result),result); }
  try{
    for(let i=0;i<localStorage.length;i++){
      const key=localStorage.key(i);
      if(key?.startsWith(pendingPrefix)) include(readResult(localStorage.getItem(key)));
    }
    if(!pendingOnly) include(readResult(localStorage.getItem(resultStorageKey)));
  }catch{ /* Storage may be disabled. The open settlement still has its URL payload. */ }
  if(!pendingOnly) include(lastResult);
  return results;
}
async function historyRequest(options={}){
  const response=await fetch('/history',{...options,signal:AbortSignal.timeout(4000)});
  if(!response.ok){
    if(response.status===404) throw Error('当前本机服务尚未加载战绩接口');
    throw Error(await response.text());
  }
  return response;
}
// AI辅助：协助修复战绩服务暂时不可用时的补存，成功归档后再清除该局的暂存项。
async function archiveResults(results,archived=new Set()){
  for(const [id,result] of results){
    if(!archived.has(id)){
      await historyRequest({method:'POST',headers:{'Content-Type':'application/json'},
        body:JSON.stringify(result),keepalive:true});
    }
    if(result===lastResult) resultRetained=true;
    // Each round owns one key, so another tab can queue a new round during this request.
    try{localStorage.removeItem(pendingPrefix+id);}catch{}
  }
}
async function rememberResult(result){
  try{
    const previous=readResult(localStorage.getItem(resultStorageKey));
    const id=resultKey(result);
    if(previous && resultKey(previous)!==id){
      localStorage.setItem(pendingPrefix+resultKey(previous),JSON.stringify(previous));
    }
    const json=JSON.stringify(result);
    localStorage.setItem(pendingPrefix+id,json);
    resultRetained=true;
    localStorage.setItem(resultStorageKey,json);
  }catch{ /* Keep the result URL until either local storage or the service confirms a copy. */ }
  try{
    await archiveResults(browserResults());
    $('results-note').hidden=true;
    $('results-retry-save').hidden=true;
  }catch(error){
    $('results-note').textContent=resultRetained
      ? '本局已在浏览器留存，可以返回。'+error.message+'；服务恢复后会补存。'
      : '战绩尚未保存，请保留这张结算页或复制当前网址。'+error.message;
    $('results-note').hidden=false;
    $('results-retry-save').hidden=false;
  }
}
const historyColumns=[
  ['date','日期'],['mode','模式'],['player','玩家'],['rank','评级'],['score','分数'],
  ['completion','得分率'],['maxCombo','Combo'],['perfect','Perfect'],['great','Great'],
  ['good','Good'],['miss','Miss'],['status','状态']
];
function historyValue(row,key){
  if(key==='date')return row.finishedAt ? Date.parse(row.finishedAt) : null;
  if(key==='rank')return ({'D':0,'C':1,'B':2,'A':3,'S':4,'φ':5})[row.rank] ?? null;
  if(['score','completion','maxCombo','perfect','great','good','miss'].includes(key)){
    const raw=key==='completion'?resultCompletion(row):row[key];
    if(raw==null||raw===''||raw==='—')return null;
    const number=Number(String(raw).replace(/[,％%]/g,''));
    return Number.isFinite(number)?number:null;
  }
  return row[key] ?? null;
}
function historyDisplay(row,key){
  if(key==='date'){
    const date=historyValue(row,key);
    return date!=null && Number.isFinite(date)?new Date(date).toLocaleString():'未知';
  }
  if(key==='completion')return resultCompletion(row);
  return row[key] ?? '—';
}
// AI辅助：按列类型转换日期、评级和数值后排序；切换升降序时，缺失值始终排在末尾。
function renderHistory(){
  const rows=historyRows.filter(row=>row.song===historySong);
  rows.sort((a,b)=>{
    const x=historyValue(a,historySort),y=historyValue(b,historySort);
    const missingX=x==null||(typeof x==='number'&&!Number.isFinite(x));
    const missingY=y==null||(typeof y==='number'&&!Number.isFinite(y));
    if(missingX||missingY)return missingX===missingY?0:missingX?1:-1;
    const cmp=typeof x==='number'&&typeof y==='number'?x-y:String(x).localeCompare(String(y),'zh-CN');
    return historyDescending?-cmp:cmp;
  });
  const head=$('history-head');head.replaceChildren();
  const header=document.createElement('tr');
  for(const [key,label] of historyColumns){
    const th=document.createElement('th'),button=document.createElement('button');
    button.type='button';button.textContent=label+(historySort===key?(historyDescending?' ↓':' ↑'):'');
    th.setAttribute('scope','col');
    if(historySort===key)th.setAttribute('aria-sort',historyDescending?'descending':'ascending');
    button.onclick=()=>{if(historySort===key)historyDescending=!historyDescending;else {historySort=key;historyDescending=true;}renderHistory();};
    th.append(button);header.append(th);
  }
  head.append(header);
  const body=$('history-body');body.replaceChildren();
  for(const row of rows){
    const tr=document.createElement('tr');
    for(const [key] of historyColumns){const td=document.createElement('td');td.textContent=String(historyDisplay(row,key));tr.append(td);}
    body.append(tr);
  }
  $('history-table-wrap').hidden=!rows.length;
  const empty=rows.length?'':historyNotice?'此曲目暂无可显示的记录。':'此曲目暂无战绩';
  $('history-message').textContent=[historyNotice,empty].filter(Boolean).join(' ');
  $('history-message').hidden=!historyNotice && !!rows.length;
  $('history-message').classList.toggle('history-empty',!rows.length);
}
async function openHistory(){
  userNavigated=true;
  const version=navigationVersion;
  $('history-open').disabled=true;$('menu-status').textContent='正在读取战绩…';
  const local=browserResults(), combined=new Map(local);
  const archived=new Set();
  let notice='';
  try{
    const records=await (await historyRequest()).json();
    for(const {result} of records){
      const id=resultKey(result);
      combined.set(id,result);
      archived.add(id);
    }
    await archiveResults(local,archived);
  }catch(error){
    notice=archived.size?'部分战绩待补存。'+error.message+'。'
      :'当前显示本浏览器留存的战绩。'+error.message+'。';
  }
  $('history-open').disabled=exited;
  if(version!==navigationVersion) return;
  historyNotice=notice;
  // AI辅助：合并档案和暂存结果后按席位展开，双人同局在选中曲目的记录中各占一行。
  historyRows=[...combined.values()].flatMap(result=>result.players.map((item,index)=>({
    ...item,song:result.songId||result.title,finishedAt:result.finishedAt,
    mode:result.mode==='dual'||result.players.length===2?'双人':'单人',
    player:item.id||('P'+(index+1)),status:item.completed?'完整演奏':'提前结束'
  })));
  historyExtras=[...new Set(historyRows.map(row=>row.song))];
  $('menu-status').textContent='';
  openLibrary('history');
}
function resultStat(label,value){
  return `<div class="result-stat"><div class="result-stat-label">${label}</div><div class="result-stat-value">${escapeHtml(value)}</div></div>`;
}
// AI辅助：协助移植队友的浏览器结算页，用Unity传回的成绩绘制本局分数、判定统计和纪录提示。
function renderResults(payload,notice=''){
  mode=payload.mode==='dual'||payload.players.length===2?'dual':'single';
  song=payload.songId||payload.title;
  const coverSong=song===hedwigTrialId?"Hedwig's Theme":song;
  $('results-song').textContent=chartTitle(song);
  const cover=$('results-cover');
  cover.alt=coverSong+' 专辑封面';
  cover.onerror=()=>{cover.onerror=null;cover.src='/pics/Logo.png';};
  cover.src='/music/'+encodeURIComponent(coverSong)+'.jpg';
  const container=$('results-players');
  container.replaceChildren();
  for(const item of payload.players){
    const card=document.createElement('article');
    card.className='result-card';
    const playerLabel=payload.players.length===1?'Solo Spell':item.id==='P2'?'Player 2':'Player 1';
    // Earlier game builds sent the previous best even on record-breaking rounds.
    const bestAfterRound=item.isNewBest?item.score:item.historicalBest;
    card.innerHTML=`<p class="result-player">${playerLabel}</p>
      <div class="result-main"><div><div class="result-score-label">本局分数</div><div class="result-score"><span>${escapeHtml(item.score)}</span>${item.isNewBest?'<span class="result-new-best">✦ New Record</span>':''}</div>
      <div class="result-best"><div class="result-best-label">历史最高分</div><div class="result-best-value">${escapeHtml(bestAfterRound)}</div></div></div>
      <div class="result-rank"><div class="result-rank-value">${escapeHtml(item.rank||'D')}</div><div class="result-completion"><span>得分率</span><strong>${escapeHtml(resultCompletion(item))}</strong></div></div></div>
      <div class="result-divider"></div><div class="result-stats">
      ${resultStat('Combo',item.maxCombo)}${resultStat('Perfect',item.perfect)}${resultStat('Great',item.great)}${resultStat('Good',item.good)}${resultStat('Miss',item.miss)}</div>
      <p class="result-status">${item.completed?'完整演奏 · 结算完成':'本局提前结束'}</p>`;
    container.append(card);
  }
  $('results-note').textContent=notice;
  $('results-note').hidden=!notice;
  show('results');
}
function leaveResults(destination){
  userNavigated=true;
  if(!lastResult || resultRetained) history.replaceState(null,'','/');
  if(destination==='library')openLibrary('play');
  else show(destination);
}
function displayRound(result){
  resultRetained=false;
  lastResult=result;
  renderResults(result);
  savePending=rememberResult(result);
}
function disconnectReturnPage(){
  clearTimeout(returnRetry);
  const socket=returnSocket;
  returnSocket=null;
  if(socket)socket.close();
}
// AI辅助：协助修复从Unity返回时重复打开页面，沿用本局启动页面的返回通道。
function listenForReturn(key,occupiedRetries=0){
  if(!key || exited || typeof WebSocket==='undefined')return;
  if(returnSocket && key===returnKey)return;
  disconnectReturnPage();
  returnKey=key;
  history.replaceState({...history.state,wandReturnKey:key},'');
  const socket=new WebSocket('ws://'+location.host+'/battle/desktop/'+encodeURIComponent(key));
  returnSocket=socket;
  let received=false;
  socket.onmessage=event=>{
    if(socket!==returnSocket || exited)return;
    const data=JSON.parse(event.data);
    if(!received){
      if(data.view==='results'){
        const json=JSON.stringify(data.result);
        const result=readResult(json);
        if(!result)return;
        history.replaceState(null,'','/results?result='+encodeURIComponent(json));
        displayRound(result);
      }else if(data.view==='menu'){
        history.replaceState(null,'','/?menu=1');
        show('menu');
      }else if(data.view==='select'){
        mode=data.mode==='single'?'single':'dual';
        history.replaceState(null,'','/?select=1&mode='+mode);
        openLibrary('play');
      }else return;
      userNavigated=true;
      received=true;
    }
    socket.send('received');
    window.focus();
  };
  socket.onclose=event=>{
    if(socket!==returnSocket)return;
    returnSocket=null;
    if(event.code===4001 || (event.code===4002 && occupiedRetries>=3) || (received && event.wasClean)){
      returnKey=null;
      if(history.state?.wandReturnKey)history.replaceState(null,'');
    }else if(!exited){
      // During reload, the previous page's socket can outlive the new page briefly.
      returnRetry=setTimeout(()=>listenForReturn(key,event.code===4002?occupiedRetries+1:0),750);
    }
  };
}
function choosePlayer(id){
  player=id;
  for(const p of ['P1','P2'])$('qr-'+p).setAttribute('aria-pressed',String(p===id));
  if(lastInfo)paint(lastInfo);
}
function paint(info, loading=false){
  lastInfo=info;
  const paired=[];
  for(const p of ['P1','P2']) {
    const state=info?.players?.[p];const live=state?.unityLive;
    const direct=state?.rtc?.connection==='connected' && state.rtc.dataChannel==='open';
    if(direct && (p==='P1' || mode==='dual'))paired.push(p);
    $(p).textContent=p+'：'+(live?'动作已连接':direct?'手机已直连 · 等待游戏接收':'等待手机连接');
    $(p).classList.toggle('connected',!!live);
  }
  const url=updateQr(info,player);
  $('controller-url').textContent=url;
  $('controller-url').hidden=!url;
  $('qr-caption').textContent=paired.includes(player)?player+' 手机已配对':url?'请用 '+player+' 的手机扫码':
    loading?'正在获取扫码入口…':pairingNotice(info);
  const ready=paired.length===(mode==='dual'?2:1);
  $('controller-instructions').textContent=ready?'手机配对已就绪，可在游戏窗口查看校准状态并开始本轮。':
    paired.length?'请用 '+(paired[0]==='P1'?'P2':'P1')+' 的手机扫码连接。':
    mode==='single'?'扫描 P1 二维码，点击“启用传感器并连接”，允许动作权限。':'两台手机分别扫描 P1、P2 二维码，点击“启用传感器并连接”，允许动作权限。';
  $('status').textContent=launchError||(ready?'手机已配对 · 可以在游戏窗口继续':url?'扫码 → 启用传感器并连接 → 校准 → 在游戏窗口开始本轮':
    '可在游戏窗口按 F2 使用鼠标试玩。');
}
async function enterRoom(startGame=true){
  show('room');$('room-panel').hidden=false;$('room-title').textContent=mode==='single'?'单人模式':'双人模式';
  $('assembly-title').textContent=mode==='single'?'独自练习':'结伴施法';
  $('P2').hidden=mode==='single';$('qr-P2').hidden=mode==='single';
  $('room-code').textContent='P1 / '+(mode==='dual'?'P2':'SOLO');
  $('room-footer').textContent=song+' · 手机与电脑连接同一 Wi-Fi 或热点';
  lastInfo=null;launchError='';
  choosePlayer('P1');paint(null,true);
  stopPairing=watchPairing(paint);
  if(startGame)await launch();
  else $('launch-battle').textContent='游戏窗口已打开';
}
async function launch(){
  if(busy)return;busy=true;launchError='';$('launch-battle').disabled=true;
  try{
    const headers={'Content-Type':'application/json','X-Wand-Return-Page':'1'};
    const response=await fetch('/battle/start',{method:'POST',headers,body:JSON.stringify({mode,song,scene})});
    if(!response.ok)throw Error(await response.text());
    const started=await response.json();
    if(started.returnKey){
      history.replaceState({wandReturnKey:started.returnKey},'','/pair');
      listenForReturn(started.returnKey);
    }
    $('launch-battle').textContent='游戏窗口已打开';
  }catch(error){launchError=error.message;$('status').textContent=launchError;$('launch-battle').textContent='重试打开游戏';}
  finally{busy=false;$('launch-battle').disabled=false;}
}
for(const button of document.querySelectorAll('[data-action]'))button.onclick=()=>{
  userNavigated=true;mode=button.dataset.action==='solo'?'single':'dual';openLibrary('play');
};
$('back').onclick=()=>{show('menu');};
$('launch-battle').onclick=launch;
$('qr-P1').onclick=()=>choosePlayer('P1');$('qr-P2').onclick=()=>choosePlayer('P2');
$('results-select').onclick=()=>leaveResults('library');
$('results-menu').onclick=()=>leaveResults('menu');
$('results-retry-save').onclick=()=>{savePending=rememberResult(lastResult);};
$('history-open').onclick=openHistory;
$('history-back').onclick=()=>openLibrary('history');

function storedExit(){
  try{return localStorage.getItem(exitKey);}catch{return null;}
}
function showExited(){
  if(exited)return;
  exited=true;userNavigated=true;
  if(returnSocket || returnKey){
    disconnectReturnPage();
    returnKey=null;
    if(history.state?.wandReturnKey)history.replaceState(null,'');
  }
  if(!$('library').hidden)library.stop();
  show('menu');
  updateQr(null,player);
  $('controller-url').textContent='';$('controller-url').hidden=true;
  const quit=$('quit-game');
  for(const button of document.querySelectorAll('.menu button'))button.disabled=button!==quit;
  quit.disabled=false;quit.setAttribute('aria-label','关闭此页');
  $('quit-label').textContent='关闭此页';$('quit-english').textContent='CLOSE TAB';$('quit-link').textContent='关闭 ↗';
  $('menu-status').textContent='游戏已退出。可以关闭这个标签页。';
}
// AI辅助：协助同步同一实例的退出状态，避免旧配对页再次向已停止的服务发送退出请求。
function receiveExit(id){
  if(typeof id!=='string' || !id)return;
  exitNotice=id;
  if(desktopInstance===undefined)return;
  // Prior desktop services have no instance ID. Only accept a new notice on such pages.
  if(desktopInstance ? id===desktopInstance : id!==exitAtLoad)showExited();
}
function closeTab(){
  try{window.close();}catch{ /* The user can close a browser-owned tab manually. */ }
}
async function readBattleStatus(){
  try{
    const response=await fetch('/battle/status',{cache:'no-store',signal:AbortSignal.timeout(2500)});
    return response.ok?await response.json():null;
  }catch{return null;}
}
try{
  exitChannel=new BroadcastChannel(exitKey);
  exitChannel.onmessage=event=>receiveExit(event.data);
}catch{ /* Storage events also reach other tabs. */ }
window.addEventListener('storage',event=>{if(event.key===exitKey)receiveExit(event.newValue);});
window.addEventListener('pagehide',()=>{if(returnSocket || returnKey)disconnectReturnPage();});
window.addEventListener('pageshow',()=>{receiveExit(storedExit());listenForReturn(returnKey);});
listenForReturn(returnKey);
const startupStatus=readBattleStatus().then(status=>{
  desktopInstance=status?.instanceId || '';
  receiveExit(exitNotice || storedExit());
  return status;
});

// AI辅助：先等本局保存尝试结束，再携服务实例标识请求退出；收不到回包时重新检查状态。
$('quit-game').onclick=async()=>{
  if(exited){closeTab();return;}
  userNavigated=true;$('quit-game').disabled=true;
  $('menu-status').textContent='正在退出游戏…';
  try{
    await savePending;
    await startupStatus;
    receiveExit(storedExit());
    if(exited){closeTab();return;}
    const headers={'Content-Type':'application/json'};
    if(desktopInstance)headers['X-Wand-Instance']=desktopInstance;
    let response;
    try{
      response=await fetch('/battle/quit',{method:'POST',headers,body:'{}',signal:AbortSignal.timeout(12000)});
    }catch{
      const status=await readBattleStatus();
      receiveExit(storedExit());
      if(exited || (desktopInstance && status?.instanceId && desktopInstance!==status.instanceId)){
        showExited();closeTab();return;
      }
      $('menu-status').textContent=status?'本机游戏服务仍在运行，请重试退出。':'当前连不上本机游戏服务。如果游戏窗口已经关闭，可以直接关闭此页。';
      return;
    }
    if(!response.ok)throw Error(await response.text());
    const reply=await response.json();
    if(reply.stopping===true){
      const id=desktopInstance || 'legacy-'+Date.now();
      try{localStorage.setItem(exitKey,id);}catch{}
      try{exitChannel?.postMessage(id);}catch{}
    }else if(reply.alreadyStopped!==true)throw Error('本机游戏服务未确认退出，请重试。');
    showExited();closeTab();
  }catch(error){
    receiveExit(storedExit());
    if(!exited)$('menu-status').textContent='退出失败：'+error.message;
  }finally{$('quit-game').disabled=false;}
};
(async()=>{
  const params=new URLSearchParams(location.search);
  if(params.has('result')){
    const result=readResult(params.get('result'));
    if(result){
      displayRound(result);return;
    }
  }
  if(params.get('demo')==='1'){
    renderResults({songId:"Hedwig's Theme",mode:'single',players:[{
      id:'P1',score:'1000000.00',historicalBest:'1000000.00',isNewBest:true,rank:'φ',
      completion:'100.00%',maxCombo:913,perfect:913,great:0,good:0,miss:0,completed:true
    }]},'演示成绩');return;
  }
  const pending=browserResults(true);
  if(pending.size) savePending=archiveResults(pending).catch(()=>{});
  if(location.pathname==='/results'||params.has('result')){
    let recent;
    try{recent=readResult(localStorage.getItem(resultStorageKey));}catch{}
    if(recent)renderResults(recent,'最近一局成绩');
    else leaveResults('library');
    return;
  }
  if(params.has('select')){
    mode=params.get('mode')==='single'?'single':'dual';
    openLibrary('play');return;
  }
  if(params.has('menu')){show('menu');return;}
  try{const data=await startupStatus;if(data?.running&&!data.returning&&!userNavigated){mode=data.mode;song=data.song;scene=data.scene||'GreatHall';await enterRoom(false);}}
  catch{}
})();
