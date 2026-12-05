#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class CalibratedScreenAimChecks
    {
        private static int checks;
        private static void Require(bool ok,string why)
        {checks++;if(!ok)throw new Exception("SCREEN AIM CHECK FAILED: "+why);}
        private static Quaternion RotationVector(Vector3 v) => v.magnitude<.00001f?Quaternion.identity:Quaternion.AngleAxis(v.magnitude,v.normalized);
        private static Vector2 Evaluate(Quaternion q,ScreenAimProfile p,out Quaternion r)
        {Require(CalibratedScreenAim.TryEvaluate(q,p,out var point,out r),"valid comfortable pose");return point;}

        [MenuItem("MusicGame/Check Calibrated Screen Aim")]
        public static void Run()
        {
            checks=0;var p=new ScreenAimProfile();
            Require(p.horizontalSensitivity==.6f && p.verticalSensitivity==.6f,"both axes default to 0.6");
            var anchor=new Vector2(.72f,.66f);
            Require(Vector2.Distance(CalibratedScreenAim.MapAroundAnchor(Vector2.zero,anchor),anchor)<.00001f,
                "neutral pose stays at the configured default anchor");
            Require(Vector2.Distance(CalibratedScreenAim.MapAroundAnchor(new Vector2(-1,0),anchor),new Vector2(0,anchor.y))<.00001f &&
                Vector2.Distance(CalibratedScreenAim.MapAroundAnchor(new Vector2(1,0),anchor),new Vector2(1,anchor.y))<.00001f,
                "full horizontal input reaches both viewport edges from an off-center anchor");
            Require(Vector2.Distance(CalibratedScreenAim.MapAroundAnchor(new Vector2(0,-1),anchor),new Vector2(anchor.x,0))<.00001f &&
                Vector2.Distance(CalibratedScreenAim.MapAroundAnchor(new Vector2(0,1),anchor),new Vector2(anchor.x,1))<.00001f,
                "full vertical input reaches both viewport edges from an off-center anchor");
            Require(Evaluate(Quaternion.identity,p,out _)==CalibratedScreenAim.Center,"neutral at centre");
            Require(Evaluate(Quaternion.AngleAxis(1,Vector3.forward),p,out _)==CalibratedScreenAim.Center,"tiny hand noise stays in dead zone");
            var small=Evaluate(Quaternion.AngleAxis(-5,Vector3.forward),p,out _);
            Require(small.x>.5f && small.x<.53f,"five-degree motion must not traverse screen");
            float previous=.5f;
            for(int degrees=0;degrees<=130;degrees++) {
                var q=Quaternion.AngleAxis(-degrees,Vector3.right);
                var point=Evaluate(q,p,out var visual);
                Require(Mathf.Abs(point.x-.5f)<.00001f && point.y>=previous-.00001f,"outward sweep must rise without sideways jump or reversal");
                Require(Mathf.Abs((visual*Vector3.up).z)<=Mathf.Sin(12*Mathf.Deg2Rad)+.00001f,"outward display limited independently");
                previous=point.y;
                var neg=new Quaternion(-q.x,-q.y,-q.z,-q.w);
                Require(Vector2.Distance(point,Evaluate(neg,p,out _))<.00001f,"quaternion sign change is invisible");
            }
            Require(!CalibratedScreenAim.TryEvaluate(Quaternion.AngleAxis(179,Vector3.right),p,out _,out _),"outside comfortable hemisphere must not wrap");
            Require(!CalibratedScreenAim.TryEvaluate(new Quaternion(float.NaN,0,0,1),p,out _,out _),"bad sensor value rejected");
            foreach(int order in new[]{0,1}) foreach(float h in new[]{-40f,-20f,0f,20f,40f}) {
                Vector2 last=Vector2.zero;
                for(int u=0;u<=100;u++) {
                    var x=Quaternion.AngleAxis(-u,Vector3.right);var z=Quaternion.AngleAxis(-h,Vector3.forward);
                    var point=Evaluate(order==0?x*z:z*x,p,out _);
                    Require(Mathf.Sign(point.x-.5f)==Mathf.Sign(h) || h==0 || Mathf.Abs(point.x-.5f)<.00001f,"diagonal must not reverse left/right");
                    if(u>0)Require(Vector2.Distance(point,last)<.02f && point.y>=last.y-.0001f,"continuous diagonal through camera-facing angles");
                    last=point;
                }
            }
            var hAxis=new Vector3(0,.6f,-.8f);var uAxis=new Vector3(-.95f,.2f,-.1f).normalized;
            Require(CalibratedScreenAim.TryCalibrate(RotationVector(-hAxis*40),RotationVector(hAxis*55),
                RotationVector(uAxis*35),RotationVector(-uAxis*45),out var learned,out _),"learn actual user axes and asymmetric ranges");
            // Test the fitted axes at unit gain, independent of the chosen default sensitivity.
            learned.horizontalSensitivity=learned.verticalSensitivity=1;
            Require(Vector2.Distance(Evaluate(RotationVector(uAxis*35),learned,out _),new Vector2(.5f,.78f))<.0001f,"calibrated upward gesture has no horizontal coupling");
            Require(Vector2.Distance(Evaluate(RotationVector(-hAxis*40),learned,out _),new Vector2(.14f,.5f))<.0001f,"left gesture reaches left boundary without vertical coupling");
            var loaded=JsonUtility.FromJson<ScreenAimProfile>(JsonUtility.ToJson(learned));
            Require(loaded.IsValid && Vector2.Distance(Evaluate(RotationVector(hAxis*30+uAxis*20),loaded,out _),
                Evaluate(RotationVector(hAxis*30+uAxis*20),learned,out _))<.00001f,"saved range reproduces motion");
            Require(!CalibratedScreenAim.TryCalibrate(RotationVector(-hAxis*30),RotationVector(hAxis*30),
                RotationVector(hAxis*40),RotationVector(-hAxis*40),out _,out _),"near-parallel calibration rejected instead of amplification");
            Require(!CalibratedScreenAim.TryCalibrate(RotationVector(-hAxis*5),RotationVector(hAxis*5),
                RotationVector(uAxis*40),RotationVector(-uAxis*40),out _,out _),"tiny calibration rejected");
            var held=Evaluate(RotationVector(hAxis*25+uAxis*25),learned,out _);
            for(int i=0;i<1000;i++)Require(Evaluate(RotationVector(hAxis*25+uAxis*25),learned,out _)==held,"held pose never accumulates movement");
            Require(Evaluate(Quaternion.identity,learned,out _)==CalibratedScreenAim.Center,"returns to centre after repeated swings");
            CheckVisibleTip();CheckControllerSwitch();
            Debug.Log("CALIBRATED SCREEN AIM CHECKS PASS: "+checks+" assertions; comfortable cardinal/diagonal sweeps, pole crossing, small motion, calibration, held pose, visible tip, original mode.");
        }

        private static void CheckVisibleTip()
        {
            var go=new GameObject("Isolated screen aim camera");
            try {
                var camera=go.AddComponent<Camera>();camera.fieldOfView=75;
                camera.transform.position=new Vector3(20,1000,0);camera.transform.rotation=Quaternion.Euler(3,8,0);
                foreach(float aspect in new[]{1600f/900,800f/900}) {
                    camera.aspect=aspect;
                    for(int x=-50;x<=50;x+=10)for(int y=-40;y<=40;y+=10) {
                        var point=Evaluate(RotationVector(new Vector3(-y,0,-x)),new ScreenAimProfile(),out var rotation);
                        var world=camera.transform.rotation*rotation;
                        var grip=CalibratedScreenAim.GripForTip(camera,point,1.55f,world,.64f);
                        var actual=camera.WorldToViewportPoint(grip+world*Vector3.up*.64f);
                        Require(actual.z>.05f && Vector2.Distance(point,new Vector2(actual.x,actual.y))<.0002f,"visible mesh tip is the judgement point in single/split views");
                    }
                }
            } finally {UnityEngine.Object.DestroyImmediate(go);}
        }

        private static void CheckControllerSwitch()
        {
            const string key="RhythmWand.PveNotes.ScreenAim.v1.P1.Enabled";
            bool existed=PlayerPrefs.HasKey(key);int saved=PlayerPrefs.GetInt(key,1);
            var root=new GameObject("Isolated screen aim controller");root.SetActive(false);
            try {
                var receiver=root.AddComponent<UdpReceiver>();
                var cameraObject=new GameObject("Camera");cameraObject.transform.SetParent(root.transform);
                var camera=cameraObject.AddComponent<Camera>();camera.fieldOfView=75;camera.aspect=16f/9;
                var wandObject=new GameObject("Wand");wandObject.transform.SetParent(root.transform);
                var wand=wandObject.AddComponent<BrowserWandController>();wand.UseMainProjectTranslation();
                wand.Configure(receiver,"P1",Color.cyan,30,camera);
                var apply=typeof(UdpReceiver).GetMethod("Apply",BindingFlags.NonPublic|BindingFlags.Instance);
                var update=typeof(BrowserWandController).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Instance);
                int seq=0;
                void Feed(float beta,float ax=0) {
                    seq++;
                    apply.Invoke(receiver,new object[]{new MotionPacket {type="browser-motion",roomId="WEB",playerId="P1",streamId="aim-test",seq=seq,
                        sampleTime=seq/60d,alpha=0,beta=beta,gamma=0,calibrationId=0,
                        serverTimestamp=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),acceleration=new Acceleration {available=true,x=ax}}});
                    update.Invoke(wand,null);
                }
                Feed(50);wand.SetScreenAimEnabled(true);
                for(int i=0;i<150;i++)Feed(85,8);
                var point=camera.WorldToViewportPoint(wand.WandTipWorldPosition);
                Require(Mathf.Abs(point.x-.5f)<.002f && point.y>.72f,"controller rises without accelerometer sideways drift");
                wand.SetScreenAimEnabled(false);
                for(int i=0;i<250;i++)Feed(85);
                Require(Quaternion.Angle(wand.transform.localRotation,Quaternion.AngleAxis(-35,Vector3.right))<.1f,"switch restores original 3D rotation");
                Require(Vector3.Distance(wand.transform.localPosition,new Vector3(0,-.43f,1.55f))<.02f,"original spring returns to original grip");
                wand.SetScreenAimEnabled(true);wand.Recenter();Feed(85);
                var centre=camera.WorldToViewportPoint(wand.WandTipWorldPosition);
                Require(Vector2.Distance(new Vector2(centre.x,centre.y),CalibratedScreenAim.Center)<.001f,"new mode recenter puts actual tip at centre");
                var lowerRight=new Vector2(.72f,.66f);
                wand.SetScreenAimAnchor(lowerRight);wand.Recenter();Feed(85);
                var anchored=camera.WorldToViewportPoint(wand.WandTipWorldPosition);
                Require(Vector2.Distance(new Vector2(anchored.x,anchored.y),lowerRight)<.001f,
                    "screen aim anchor places the actual wand tip at the requested lower-right start point");
                wand.SetScreenAimTargetFrozen(true);Feed(120);
                var frozen=camera.WorldToViewportPoint(wand.WandTipWorldPosition);
                Require(Vector2.Distance(new Vector2(frozen.x,frozen.y),lowerRight)<.001f,
                    "calibration freeze keeps the actual tip at the anchor while orientation changes");
                wand.SetScreenAimTargetFrozen(false);
            } finally {
                UnityEngine.Object.DestroyImmediate(root);
                if(existed)PlayerPrefs.SetInt(key,saved);else PlayerPrefs.DeleteKey(key);
            }
        }
    }
}
#endif
