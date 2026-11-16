#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class NaturalWandChecks
    {
        private static int checks;
        private static void Require(bool ok,string message)
        {checks++;if(!ok)throw new Exception("NATURAL WAND CHECK FAILED: "+message);}
        private static StabilizedOrientation Stable(Quaternion q,int epoch=1) =>
            new StabilizedOrientation{x=q.x,y=q.y,z=q.z,w=q.w,epoch=epoch,tracking=true};
        private static MotionPacket Packet(int seq,float alpha=0,float beta=50,float gamma=0,
            StabilizedOrientation stable=null,int calibration=0) => new MotionPacket {
                type="browser-motion",roomId="WEB",playerId="P1",streamId="natural-wand-test",
                seq=seq,sampleTime=seq/100d,calibrationId=calibration,alpha=alpha,beta=beta,gamma=gamma,
                stabilizedOrientation=stable,serverTimestamp=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                acceleration=new Acceleration{available=true}};

        public static void Run()
        {
            checks=0;
            var stable=new StableBrowserRotation();var original=new BrowserPoseMapper();
            for(int i=1;i<=600;i++) {
                var p=Packet(i,Mathf.Sin(i*.02f)*25,50+Mathf.Sin(i*.03f)*30,Mathf.Cos(i*.01f)*20);
                // Old cached phone pages may still send the rejected gyro pose.
                p.stabilizedOrientation=Stable(Quaternion.Euler(i*7,i*11,i*3));
                stable.Sample(p,false);original.Sample(p);
                Require(Quaternion.Angle(stable.Rotation,original.Rotation)<.05f,"OFF uses original rotation, ignoring obsolete gyro pose");
                CalibratedScreenAim.TryEvaluate(original.Rotation,new ScreenAimProfile(),out var oldPoint,out _);
                CalibratedScreenAim.TryEvaluate(stable.Rotation,new ScreenAimProfile(),out var newPoint,out _);
                Require(Vector2.Distance(oldPoint,newPoint)<.0001f,"same orientation retains existing aim mapping");
            }
            CheckBoundedSmoothing();
            CheckTip();CheckController();
            Debug.Log("NATURAL WAND CHECKS PASS: "+checks+" assertions; original orientation when OFF, bounded jitter smoothing, repeated diagonal motion, held pose, natural tip and calibration. No real-phone drift guarantee.");
        }
        private static void CheckBoundedSmoothing()
        {
            var smoother=new StableBrowserRotation();var reference=new BrowserPoseMapper();
            var p=Packet(1);smoother.Sample(p,true);reference.Sample(p);
            for(int i=2;i<2002;i++) {
                p=Packet(i,35*Mathf.Sin(i*.03f),50+50*Mathf.Sin(i*.027f),40*Mathf.Cos(i*.025f),
                    new StabilizedOrientation{w=float.NaN,epoch=i});
                smoother.Sample(p,true);reference.Sample(p);
                Require(Quaternion.Angle(smoother.Rotation,reference.Rotation)<.85f,"smoothing stays within 0.75 degrees plus float tolerance during diagonal motion");
            }
            var target=Quaternion.Inverse(BrowserPoseMapper.ToUnity(0,50,0))*BrowserPoseMapper.ToUnity(20,80,-15);
            for(int i=2002;i<=32002;i++) {
                smoother.Sample(Packet(i,20,80,-15,Stable(Quaternion.Euler(i,i*.3f,i*.7f))),true);
                Require(Quaternion.Angle(smoother.Rotation,target)<.85f,"five-minute held target cannot accumulate gyro correction");
            }
            Require(Quaternion.Angle(smoother.Rotation,target)<.1f,"smoothing converges to held raw pose");
            smoother.Sample(Packet(32003,-25,65,12),false);
            target=Quaternion.Inverse(BrowserPoseMapper.ToUnity(0,50,0))*BrowserPoseMapper.ToUnity(-25,65,12);
            Require(Quaternion.Angle(smoother.Rotation,target)<.05f&&!smoother.Tracking,"OFF immediately restores raw pose without residual offset");
            var before=smoother.Rotation;
            smoother.Sample(Packet(32002,0,0,0),true);
            Require(Quaternion.Angle(smoother.Rotation,before)<.05f,"out-of-order packets cannot move pose");
            smoother.Sample(Packet(32004,float.NaN),true);
            Require(Quaternion.Angle(smoother.Rotation,before)<.05f,"invalid raw data rejected");
            p=Packet(32030,30,40,-20);smoother.Sample(p,true);
            target=Quaternion.Inverse(BrowserPoseMapper.ToUnity(0,50,0))*BrowserPoseMapper.ToUnity(30,40,-20);
            Require(Quaternion.Angle(smoother.Rotation,target)<.05f,"gap snaps to raw pose instead of integrating missing motion");
            smoother.Recenter(p,true);
            Require(Quaternion.Angle(smoother.Rotation,Quaternion.identity)<.05f,"manual recenter resets origin");
            smoother.Sample(Packet(32031,15,70,20,calibration:1),true);
            Require(Quaternion.Angle(smoother.Rotation,Quaternion.identity)<.05f,"phone calibration resets origin");
            p=Packet(1,10,90,10);p.streamId="second-phone";smoother.Sample(p,true);
            Require(Quaternion.Angle(smoother.Rotation,Quaternion.identity)<.05f,"new phone stream resets origin");
        }
        private static void CheckTip()
        {
            var go=new GameObject("Natural tip camera");
            try {
                var camera=go.AddComponent<Camera>();camera.fieldOfView=75;
                camera.transform.position=new Vector3(20,1000,0);
                foreach(float aspect in new[]{16f/9,8f/9}) {
                    camera.aspect=aspect;
                    for(int pitch=-110;pitch<=110;pitch+=10)for(int twist=-150;twist<=150;twist+=15) {
                        var q=Quaternion.Euler(pitch,twist,30);
                        var point=new Vector2(.275f+(pitch+110)/220f*.45f,.32f+(twist+150)/300f*.38f);
                        var grip=CalibratedScreenAim.GripForTip(camera,point,1.55f,q,.64f);
                        var visible=camera.WorldToViewportPoint(grip+q*Vector3.up*.64f);
                        Require(Vector2.Distance(point,new Vector2(visible.x,visible.y))<.0002f,"all natural tilts/twists keep visible tip on target");
                    }
                }
            } finally {UnityEngine.Object.DestroyImmediate(go);}
        }
        private static void CheckController()
        {
            var keys=new[]{"Enabled","NaturalRotation","DriftReduction","BoundedSmoothing.v2"};
            var existed=new bool[keys.Length];var saved=new int[keys.Length];
            for(int i=0;i<keys.Length;i++) {keys[i]="RhythmWand.PveNotes.ScreenAim.v1.P1."+keys[i];existed[i]=PlayerPrefs.HasKey(keys[i]);saved[i]=PlayerPrefs.GetInt(keys[i]);}
            var root=new GameObject("Natural controller isolated test");root.SetActive(false);
            try {
                var receiver=root.AddComponent<UdpReceiver>();
                var cam=new GameObject("Camera");cam.transform.SetParent(root.transform);
                var camera=cam.AddComponent<Camera>();camera.fieldOfView=75;camera.aspect=16f/9;
                var obj=new GameObject("Wand");obj.transform.SetParent(root.transform);
                var wand=obj.AddComponent<BrowserWandController>();wand.UseMainProjectTranslation();wand.Configure(receiver,"P1",Color.cyan,30,camera);
                PlayerPrefs.SetInt(keys[2],1);PlayerPrefs.DeleteKey(keys[3]);wand.InitializeScreenAim();
                Require(wand.JitterSmoothing,"bounded jitter smoothing is enabled by default when no preference exists");
                var apply=typeof(UdpReceiver).GetMethod("Apply",BindingFlags.NonPublic|BindingFlags.Instance);
                var update=typeof(BrowserWandController).GetMethod("Update",BindingFlags.NonPublic|BindingFlags.Instance);int seq=0;
                void Feed(float beta,float gamma=0) {apply.Invoke(receiver,new object[]{Packet(++seq,0,beta,gamma)});update.Invoke(wand,null);}
                Feed(50);wand.SetScreenAimEnabled(true);wand.SetNaturalRotation(true);
                for(int i=0;i<200;i++)Feed(90,25);
                var tip=camera.WorldToViewportPoint(wand.WandTipWorldPosition);var natural=wand.transform.rotation;
                Require(Quaternion.Angle(natural,Quaternion.Inverse(BrowserPoseMapper.ToUnity(0,50,0))*BrowserPoseMapper.ToUnity(0,90,25))<.1f,"natural model follows full wrist pose");
                wand.SetNaturalRotation(false);for(int i=0;i<200;i++)Feed(90,25);
                var simplified=camera.WorldToViewportPoint(wand.WandTipWorldPosition);
                Require(Vector3.Distance(tip,simplified)<.0002f,"visual toggle does not move judged tip");
                Require(Quaternion.Angle(natural,wand.transform.rotation)>20,"natural tilt materially restores depth rotation");
                wand.Recenter();Feed(90,25);
                var centred=camera.WorldToViewportPoint(wand.WandTipWorldPosition);
                Require(Vector2.Distance(new Vector2(centred.x,centred.y),CalibratedScreenAim.Center)<.001f,"manual calibration still works");
            } finally {
                UnityEngine.Object.DestroyImmediate(root);
                for(int i=0;i<keys.Length;i++){if(existed[i])PlayerPrefs.SetInt(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);}
            }
        }
    }
}
#endif
