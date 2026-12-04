import {initSongLibrary} from './song-library.js';
import {initMapLibrary} from './map-library.js';
const $=id=>document.getElementById(id);
let mode='dual',song="Hedwig's Theme",scene='GreatHall',player='P1',lastInfo=null,busy=false,launchError='';
const library=initSongLibrary({onCancel:()=>show('menu'),onSelect:()=>{
  song=library.getSelectedSongId();enterMap();
}});
const map=initMapLibrary({onCancel:()=>show('library'),onSelect:()=>{
  scene=map.getSelectedScene();enterRoom();
}});
function show(id){for(const name of ['menu','library','map','room'])$(name).hidden=name!==id;}
function enterMap(){show('map');map.open();}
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
    const response=await fetch('/battle/start',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({mode,song,scene})});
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
setInterval(()=>{if(!$('room').hidden&&!busy)refresh();},1000);
(async()=>{
  if(new URLSearchParams(location.search).has('select'))return;
  try{const data=await (await fetch('/battle/status')).json();if(data.running){mode=data.mode;song=data.song;scene=data.scene||'GreatHall';await enterRoom();}}
  catch{}
})();
