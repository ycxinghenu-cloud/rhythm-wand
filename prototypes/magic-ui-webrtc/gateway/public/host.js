// Existing UI and song library. Room status comes from the local Python service.
import { initSongLibrary } from './song-library.js';
const menuScreen=document.querySelector('#menu'),roomScreen=document.querySelector('#room');
const status=document.querySelector('#status'),panel=document.querySelector('#room-panel');
let timer=null,generation=0,lastUrl='';
function showMenu() {
  generation++;clearTimeout(timer);timer=null;
  document.querySelector('#library').hidden=true;
  roomScreen.hidden=true;menuScreen.hidden=false;panel.hidden=true;
  status.textContent='正在创建房间…';
}
async function updateRoom(current) {
  try {
    const response=await fetch('/info',{cache:'no-store'});
    if(!response.ok)throw Error('连接服务不可用');
    const data=await response.json();
    if(current!==generation)return;
    if(!data.url){panel.hidden=true;lastUrl='';status.textContent='正在等待 HTTPS 入口，请稍候；长时间无响应时请查看启动窗口。';}
    else {
      panel.hidden=false;
      status.textContent=data.lanAvailable?'请让手机扫描二维码或输入下方地址。':'电脑网络已改变，请重启连接服务并重新扫码。';
      document.querySelector('#room-code').textContent=data.roomId;
      document.querySelector('#controller-url').textContent=data.url;
      if(lastUrl!==data.url){document.querySelector('#qr').src='/qr.png?v='+Date.now();lastUrl=data.url;}
      document.querySelector('#network-addresses').textContent='电脑与手机须连接同一可互通的 Wi-Fi 或热点。手机点击中央按钮授权；动作通过局域网直连，连接失败时请检查防火墙。';
      for(const player of ['P1','P2']) {
        const state=data.players[player],element=document.querySelector('#'+player);
        element.textContent=`${player}：${state.connected?'动作已连接':state.connecting?'等待动作数据':state.reserved?'等待原玩家重连':'等待连接'}`;
        element.classList.toggle('connected',state.connected);
      }
    }
  } catch {
    if(current===generation){panel.hidden=true;lastUrl='';status.textContent='连接服务已停止，请重新启动网页界面。';}
  } finally {if(current===generation)timer=setTimeout(()=>updateRoom(current),500);}
}
function enterCoop() {
  menuScreen.hidden=true;roomScreen.hidden=false;
  clearTimeout(timer);updateRoom(++generation);
}
document.querySelector('[data-action="coop"]').addEventListener('click',enterCoop);
document.querySelector('#back').addEventListener('click',showMenu);
const songLibrary=initSongLibrary(showMenu);
document.querySelector('[data-action="library"]').addEventListener('click',()=>{
  menuScreen.hidden=true;songLibrary.open();
});
