import {initSongLibrary} from './song-library.js';
import {initMapLibrary} from './map-library.js';
import {pairingNotice, qrDisplay, watchPairing} from './pair-state.mjs';
const $=id=>document.getElementById(id);
let mode='dual',song="Hedwig's Theme",scene='GreatHall',player='P1',lastInfo=null,busy=false,launchError='';
let stopPairing, userNavigated=false;
const updateQr=qrDisplay($('qr'),$('qr-frame'));
const library=initSongLibrary({onCancel:()=>show('menu'),onSelect:()=>{
  song=library.getSelectedSongId();show('map');mapLibrary.open();
}});
const mapLibrary=initMapLibrary({
  onCancel:()=>{show('library');library.open();},
  onSelect:()=>{scene=mapLibrary.getSelectedScene();enterRoom();}
});
function show(id){
  if(stopPairing){stopPairing();stopPairing=null;}
  for(const name of ['menu','library','map','room'])$(name).hidden=name!==id;
}
function choosePlayer(id){
  player=id;
  for(const p of ['P1','P2'])$('qr-'+p).setAttribute('aria-pressed',String(p===id));
  if(lastInfo)paint(lastInfo);
}
function paint(info, loading=false){
  lastInfo=info;
  for(const p of ['P1','P2']) {
    const state=info?.players?.[p];const live=state?.unityLive;
    const direct=state?.rtc?.connection==='connected' && state.rtc.dataChannel==='open';
    $(p).textContent=p+'：'+(live?'动作已连接':direct?'手机已直连 · 等待游戏接收':'等待手机连接');
    $(p).classList.toggle('connected',!!live);
  }
  const url=updateQr(info,player);
  $('controller-url').textContent=url;
  $('controller-url').hidden=!url;
  $('qr-caption').textContent=url?'请用 '+player+' 的手机扫码':
    loading?'正在获取扫码入口…':pairingNotice(info);
  $('status').textContent=launchError||(url?'扫码 → 启用传感器并连接 → 校准 → 在游戏窗口开始本轮':
    '可在游戏窗口按 F2 使用鼠标试玩。');
}
async function enterRoom(){
  show('room');$('room-panel').hidden=false;$('room-title').textContent=mode==='single'?'单人模式':'双人模式';
  $('assembly-title').textContent=mode==='single'?'独自练习':'结伴施法';
  $('P2').hidden=mode==='single';$('qr-P2').hidden=mode==='single';
  $('room-code').textContent='P1 / '+(mode==='dual'?'P2':'SOLO');
  $('controller-instructions').textContent=mode==='single'?'扫描 P1 二维码，点击“启用传感器并连接”，允许动作权限。':
    '两台手机分别扫描 P1、P2 二维码，点击“启用传感器并连接”，允许动作权限。';
  $('room-footer').textContent=song+' · 手机与电脑连接同一 Wi-Fi 或热点';
  lastInfo=null;launchError='';
  choosePlayer('P1');paint(null,true);
  stopPairing=watchPairing(paint);
  await launch();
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
for(const button of document.querySelectorAll('[data-action]'))button.onclick=()=>{
  userNavigated=true;mode=button.dataset.action==='solo'?'single':'dual';show('library');library.open();
};
$('back').onclick=()=>{show('menu');};
$('launch-battle').onclick=launch;
$('qr-P1').onclick=()=>choosePlayer('P1');$('qr-P2').onclick=()=>choosePlayer('P2');
(async()=>{
  const params=new URLSearchParams(location.search);
  if(params.has('select')){
    mode=params.get('mode')==='single'?'single':'dual';
    show('library');library.open();return;
  }
  if(params.has('menu')){show('menu');return;}
  try{const data=await (await fetch('/battle/status')).json();if(data.running&&!userNavigated){mode=data.mode;song=data.song;scene=data.scene||'GreatHall';await enterRoom();}}
  catch{}
})();
