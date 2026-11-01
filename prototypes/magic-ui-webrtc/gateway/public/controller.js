// The original single-button controller UI and acceleration mapping are retained.
import {createMotionTransport} from '/motion-transport.mjs';
const status=document.querySelector('#status'),castButton=document.querySelector('#cast');
let playerId=null,enabled=false,permissionPending=false,motionAllowed=false,sequence=0;
let lastOrientation=null,lastOrientationTime=0,lastMotionTime=0;
let lastRotationRate={alpha:0,beta:0,gamma:0};
let lastAcceleration={x:0,y:0,z:0,available:false};
let lastAccelerationIncludingGravity={x:0,y:0,z:0},gravityEstimate={x:0,y:0,z:0};
let calibrated=false,firstMotionAt=0,sensorEventCount=0,lastDiagnostic=0;
function showStatus(text){status.textContent=text;status.hidden=!text;}
const transport=createMotionTransport({
  onPlayer(id){playerId=id;},
  onState(state,text){
    if(state!=='connected'){lastOrientation=null;lastMotionTime=0;firstMotionAt=0;}
    showStatus(state==='connected'?(calibrated?`${playerId} 已连接`:`${playerId} 已连接，请保持舒适握姿，正在校准…`):text);
  }
});
function permissionFor(api){
  if(!api)return Promise.resolve('unavailable');
  try{return typeof api.requestPermission==='function'?Promise.resolve(api.requestPermission()):Promise.resolve('granted');}
  catch{return Promise.resolve('denied');}
}
async function enableSensors(){
  if(permissionPending)return;
  permissionPending=true;transport.setPermissionPending(true);
  try{
    if(!isSecureContext)throw Error('当前页面不是安全入口，请扫描电脑生成的 HTTPS 二维码。');
    if(typeof DeviceOrientationEvent==='undefined')throw Error('浏览器不支持方向传感器，请使用 iPhone Safari 或安卓 Chrome。');
    // Request both permissions synchronously within the same button gesture on iOS.
    const [orientation,motion]=await Promise.allSettled([
      permissionFor(DeviceOrientationEvent),permissionFor(globalThis.DeviceMotionEvent)
    ]);
    if(orientation.status!=='fulfilled'||orientation.value!=='granted')throw Error('方向权限未允许，请允许后再点中央按钮。');
    motionAllowed=motion.status==='fulfilled'&&motion.value==='granted';
    enabled=true;transport.start();
  }catch(error){enabled=false;showStatus(error.message);}
  finally{permissionPending=false;transport.setPermissionPending(false);}
}
function onPress(){
  navigator.vibrate?.(20);
  if(!enabled||!transport.ready()){void enableSensors();return;}
  transport.sendControl('cast',{pressed:true});
}
function onRelease(){if(enabled)transport.sendControl('cast',{pressed:false});}
castButton.addEventListener('pointerdown',event=>{event.preventDefault();onPress();});
castButton.addEventListener('pointerup',onRelease);
castButton.addEventListener('pointercancel',onRelease);
castButton.addEventListener('contextmenu',event=>event.preventDefault());

window.addEventListener('deviceorientation',event=>{
  if(!enabled||![event.alpha,event.beta,event.gamma].every(Number.isFinite))return;
  lastOrientation={alpha:event.alpha,beta:event.beta,gamma:event.gamma};
  lastOrientationTime=performance.now();sensorEventCount++;
},true);

window.addEventListener("devicemotion", (event) => {
  if (!enabled || !motionAllowed) return;
  lastMotionTime=performance.now();
  sensorEventCount += 1;
  const rate = event.rotationRate ?? {};
  lastRotationRate = { alpha: rate.alpha ?? 0, beta: rate.beta ?? 0, gamma: rate.gamma ?? 0 };
  const linear = event.acceleration;
  const withGravity = event.accelerationIncludingGravity;
  const gravitySample = { x: withGravity?.x ?? 0, y: withGravity?.y ?? 0, z: withGravity?.z ?? 0 };
  const hasLinear = linear?.x != null || linear?.y != null || linear?.z != null;
  if (!hasLinear && (withGravity?.x != null || withGravity?.y != null || withGravity?.z != null)) {
    const b = 0.08;
    gravityEstimate = {
      x: gravityEstimate.x + (gravitySample.x - gravityEstimate.x) * b,
      y: gravityEstimate.y + (gravitySample.y - gravityEstimate.y) * b,
      z: gravityEstimate.z + (gravitySample.z - gravityEstimate.z) * b
    };
  }
  lastAcceleration = {
    x: hasLinear ? (linear.x ?? 0) : gravitySample.x - gravityEstimate.x,
    y: hasLinear ? (linear.y ?? 0) : gravitySample.y - gravityEstimate.y,
    z: hasLinear ? (linear.z ?? 0) : gravitySample.z - gravityEstimate.z,
    available: hasLinear || (withGravity?.x != null || withGravity?.y != null || withGravity?.z != null)
  };
  lastAccelerationIncludingGravity = { x: withGravity?.x ?? 0, y: withGravity?.y ?? 0, z: withGravity?.z ?? 0 };
}, true);

setInterval(()=>{
  const now=performance.now();
  if(!enabled||!transport.ready())return;
  const freshMotion=motionAllowed&&now-lastMotionTime<250;
  if(!lastOrientation||(now-lastOrientationTime>250&&!freshMotion)){
    if(now-lastDiagnostic>3000){showStatus('连接已建立，尚无有效方向数据；请轻轻转动手机并检查传感器权限。');lastDiagnostic=now;}
    return;
  }
  const sent=transport.sendMotion({type:'motion',seq:++sequence,timestamp:Date.now(),
    ...lastOrientation,rotationRate:lastRotationRate,
    acceleration:freshMotion?lastAcceleration:{x:0,y:0,z:0,available:false},
    accelerationIncludingGravity:freshMotion?lastAccelerationIncludingGravity:{x:0,y:0,z:0},
    screenAngle:screen.orientation?.angle??window.orientation??0});
  if(sent&&!calibrated){
    if(!firstMotionAt)firstMotionAt=now;
    // Same initial 2.5-second calibration as the original UI, only after valid input.
    if(now-firstMotionAt>=2500&&transport.sendControl('calibrate')){
      calibrated=true;showStatus(`${playerId} 已连接`);
    }
  }else if(sent&&now-lastDiagnostic>3000){showStatus(`${playerId} 已连接`);lastDiagnostic=now;}
},1000/60);

const isWechat=/MicroMessenger/i.test(navigator.userAgent);
if(isWechat)showStatus('请在 Safari 或 Chrome 中打开此页面。');
else if(!isSecureContext)showStatus('当前页面不是安全入口，请扫描电脑生成的 HTTPS 二维码。');
else if(typeof DeviceOrientationEvent==='undefined')showStatus('浏览器不支持方向传感器，请使用 Safari 或 Chrome。');
else if(typeof DeviceOrientationEvent.requestPermission==='function'||typeof globalThis.DeviceMotionEvent?.requestPermission==='function')
  showStatus('点击中央按钮，允许使用动作与方向传感器。');
else void enableSensors();
