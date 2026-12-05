import {initSongLibrary} from './song-library.js';
const $=id=>document.getElementById(id);
let mode='dual',song="Hedwig's Theme",player='P1',lastInfo=null,busy=false,launchError='';
const screenIds=['menu','library','room','results'];
const library=initSongLibrary({onCancel:()=>show('menu'),onSelect:()=>{
  song=library.getSelectedSongId();enterRoom();
}});
function show(id){for(const name of screenIds)$(name).hidden=name!==id;}
function clearResultUrl(){history.replaceState(null,'',location.pathname==='/results'?'/':location.pathname);}
const resultStorageKey='RhythmWand.latestResult';
function validResult(payload){return payload&&typeof payload==='object'&&Array.isArray(payload.players)&&payload.players.length>0&&payload.players.length<=2&&payload.players.every(item=>item&&typeof item==='object');}
function resultText(value,fallback='0'){return value===undefined||value===null||value===''?fallback:String(value);}
function escapeHtml(value){return String(value).replace(/[&<>"']/g,char=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[char]));}
function resultCompletion(item){
  if(item?.completion!==undefined&&item.completion!==null&&item.completion!=='')return String(item.completion).includes('%')?String(item.completion):String(item.completion)+'%';
  const score=Number(String(item?.score??'0').replace(/,/g,''));
  const total=Number(String(item?.totalScore??item?.theoreticalMaxScore??'0').replace(/,/g,''));
  return Number.isFinite(score)&&Number.isFinite(total)&&total>0?(score/total*100).toFixed(2)+'%':'0.00%';
}
function resultStat(label,value){return `<div class="result-stat"><div class="result-stat-label">${label}</div><div class="result-stat-value">${escapeHtml(resultText(value))}</div></div>`;}
function renderResults(payload){
  const players=Array.isArray(payload?.players)?payload.players:[];
  const list=players.length?players:[{id:'P1',score:'0',historicalBest:'0',rank:'D',maxCombo:0,perfect:0,great:0,good:0,miss:0,completed:false}];
  const container=$('results-players');container.style.setProperty('--result-columns','1');container.replaceChildren();
  const title=resultText(payload?.songId||payload?.title,'律动魔杖');
  if(payload?.mode==='single'||payload?.mode==='dual')mode=payload.mode;
  song=title;
  $('results-song').textContent=title;
  const cover=$('results-cover');
  cover.alt=title+' 专辑封面';
  cover.onerror=()=>{cover.onerror=null;cover.src='/pics/Logo.png';};
  cover.src='/music/'+encodeURIComponent(title)+'.jpg';
  for(const item of list){
    const card=document.createElement('article');card.className='result-card';
    const playerId=resultText(item.id,'P1');
    const status=item.completed?'完整演奏 · 结算完成':'本局提前结束 · 评级按当前成绩计算';
    card.innerHTML=`<p class="result-player">${escapeHtml(list.length===1?'Solo Spell':playerId==='P2'?'Player 2':'Player 1')}</p>
      <div class="result-main"><div><div class="result-score-label">本局分数</div><div class="result-score">${escapeHtml(resultText(item.score))}</div>
      <div class="result-best"><div class="result-best-label">历史最高分</div><div class="result-best-value">${escapeHtml(resultText(item.historicalBest))}${item.isNewBest?'<span class="result-new-best">✦ New Record</span>':''}</div></div></div>
      <div class="result-rank"><div class="result-rank-value">${escapeHtml(resultText(item.rank,'D'))}</div><div class="result-completion"><span>完成度</span><strong>${escapeHtml(resultCompletion(item))}</strong></div></div></div>
      <div class="result-divider"></div><div class="result-stats">
      ${resultStat('Combo',item.maxCombo)}${resultStat('Perfect',item.perfect)}${resultStat('Great',item.great)}${resultStat('Good',item.good)}${resultStat('Miss',item.miss)}</div>
      <p class="result-status">${escapeHtml(status)}</p>`;
    container.append(card);
  }
}
function choosePlayer(id){
  player=id;
  for(const p of ['P1','P2'])$('qr-'+p).setAttribute('aria-pressed',String(p===id));
  if(lastInfo)paint(lastInfo);
}
function paint(info){
  lastInfo=info;
  for(const p of ['P1','P2']) {
    const state=info.players?.[p];const live=state?.unityLive;
    const direct=state?.rtc?.dataChannel==='open';
    $(p).textContent=p+'：'+(live?'动作已连接':direct?'手机已直连 · 等待游戏接收':'等待手机连接');
    $(p).classList.toggle('connected',!!live);
  }
  const url=info.players?.[player]?.url||'';
  if(url!==$('controller-url').textContent){
    $('controller-url').textContent=url;
    $('qr').src='/qr.png?player='+player+'&v='+Date.now();
  }
  $('qr').alt=player+' 手机控制二维码';
  $('qr-caption').textContent='请用 '+player+' 的手机扫码';
  $('status').textContent=launchError||(!info.lanAvailable?'电脑局域网地址已变化，请重新启动整合试玩。':
    !url.startsWith('https://')?'HTTPS 入口尚未就绪；请使用启动脚本并等待隧道连通。':
    '扫码 → 启用传感器并连接 → 校准 → 在游戏窗口开始本轮');
}
async function enterRoom(){
  show('room');$('room-panel').hidden=false;$('room-title').textContent=mode==='single'?'单人模式':'双人模式';
  $('assembly-title').textContent=mode==='single'?'独自练习':'结伴施法';
  $('P2').hidden=mode==='single';$('qr-P2').hidden=mode==='single';
  $('room-code').textContent='P1 / '+(mode==='dual'?'P2':'SOLO');
  $('controller-instructions').textContent=mode==='single'?'扫描 P1 二维码，点击“启用传感器并连接”，允许动作权限。':
    '两台手机分别扫描 P1、P2 二维码，点击“启用传感器并连接”，允许动作权限。';
  $('room-footer').textContent=song+' · 手机与电脑连接同一 Wi-Fi 或热点';
  choosePlayer('P1');await refresh();await launch();
}
async function launch(){
  if(busy)return;busy=true;launchError='';$('launch-battle').disabled=true;
  try{
    const response=await fetch('/battle/start',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({mode,song})});
    if(!response.ok)throw Error(await response.text());
    $('launch-battle').textContent='游戏窗口已打开';
  }catch(error){launchError=error.message;$('status').textContent=launchError;$('launch-battle').textContent='重试打开游戏';}
  finally{busy=false;$('launch-battle').disabled=false;}
}
async function refresh(){
  try{const response=await fetch('/info',{cache:'no-store'});if(!response.ok)throw Error();paint(await response.json());}
  catch{$('status').textContent='本地连接服务未运行，请重新双击“启动整合试玩.cmd”。';}
}
for(const button of document.querySelectorAll('[data-action]'))button.onclick=()=>{
  mode=button.dataset.action==='solo'?'single':'dual';show('library');library.open();
};
$('back').onclick=()=>{show('menu');};
$('launch-battle').onclick=launch;
$('qr-P1').onclick=()=>choosePlayer('P1');$('qr-P2').onclick=()=>choosePlayer('P2');
$('results-select').onclick=()=>{clearResultUrl();show('library');library.open();};
$('results-menu').onclick=()=>{clearResultUrl();show('menu');};
setInterval(()=>{if(!$('room').hidden&&!busy)refresh();},1000);
(async()=>{
  const params=new URLSearchParams(location.search);
  if(params.has('result')){
    try{
      const payload=JSON.parse(params.get('result'));
      if(!validResult(payload))throw Error('Invalid result');
      renderResults(payload);
      try{localStorage.setItem(resultStorageKey,JSON.stringify(payload));}catch{}
      show('results');return;
    }catch{clearResultUrl();}
  }
  if(params.has('demo')){
    renderResults({title:"Hedwig's Theme",mode:'single',players:[{id:'P1',score:'1000000.00',historicalBest:'999655.00',isNewBest:true,rank:'φ',completion:'100.00%',maxCombo:913,perfect:913,great:0,good:0,miss:0,completed:true}]});
    show('results');return;
  }
  if(location.pathname==='/results'){
    try{
      const payload=JSON.parse(localStorage.getItem(resultStorageKey));
      if(validResult(payload)){renderResults(payload);show('results');return;}
    }catch{}
    show('library');library.open();return;
  }
  if(params.has('select')){show('library');library.open();return;}
  if(params.has('menu'))return;
  try{const data=await (await fetch('/battle/status')).json();if(data.running){mode=data.mode;song=data.song;await enterRoom();}}
  catch{}
})();
