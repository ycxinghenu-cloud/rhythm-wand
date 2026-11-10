using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class BrowserControlChecks
    {
        private static void Require(bool value, string reason)
        {
            if (!value) throw new Exception("BROWSER CHECK FAILED: " + reason);
        }
        private static MotionPacket Sample(long seq, float ax=0, float beta=0, string stream="test") => new MotionPacket {
            type="browser-motion", roomId="WEB", playerId="P1", streamId=stream,
            seq=seq, sampleTime=seq/60d, alpha=0, beta=beta, gamma=0, calibrationId=0,
            acceleration=new Acceleration {available=true,x=ax}
        };
        private static void Feed(BrowserPoseMapper mapper, MotionPacket packet) { mapper.Sample(packet); mapper.Step(1f/60f,true); }
        private static void Call(object target, string name) => target.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(target,null);

        [MenuItem("Tools/Motion Demo/Check Browser Control")]
        public static void Run()
        {
            var mapper=new BrowserPoseMapper();
            Require(Quaternion.Angle(BrowserPoseMapper.ToUnity(359,0,0),BrowserPoseMapper.ToUnity(1,0,0))<2.01f,"orientation wraparound");
            Feed(mapper,Sample(1,15,73));
            Require(mapper.Offset==Vector3.zero && Quaternion.Angle(mapper.Rotation,Quaternion.identity)<.01f,"initial pose must not kick or flip");
            for (int i=2;i<62;i++) Feed(mapper,Sample(i,0,73+i*.5f));
            Require(Quaternion.Angle(mapper.Rotation,Quaternion.identity)>25 && mapper.Offset.magnitude<.0001f,"rotation stays separate from translation with available acceleration");
            mapper.Reset(); Feed(mapper,Sample(1));
            for (int i=2;i<=13;i++) Feed(mapper,Sample(i,1.5f));
            Require(mapper.Offset.x>.01f,"small pure translation must be visible without rotation");
            var moved=mapper.Offset.x;
            for (int i=14;i<=253;i++) Feed(mapper,Sample(i));
            Require(mapper.Offset.magnitude<.001f && mapper.Velocity.magnitude<.005f,"stationary wand settles without drift");
            mapper.Reset(); Feed(mapper,Sample(1));
            for (int i=2;i<=1200;i++) Feed(mapper,Sample(i,80));
            Require(mapper.Offset.x<=mapper.Limits.x+.0001f && mapper.Offset.magnitude>.1f,"sustained acceleration remains bounded");
            var gap=Sample(1800,50); Feed(mapper,gap);
            Require(mapper.Offset==Vector3.zero,"long sample gap clears prior velocity and impulse");
            var calibrated=Sample(1801,50,150); calibrated.calibrationId=1;
            Feed(mapper,calibrated);
            Require(mapper.Offset==Vector3.zero && Quaternion.Angle(mapper.Rotation,Quaternion.identity)<.01f,"recalibration does not kick");
            Feed(mapper,Sample(1800,99,-80));
            Require(mapper.Offset==Vector3.zero && Quaternion.Angle(mapper.Rotation,Quaternion.identity)<.01f,"out-of-order packet ignored");
            var invalid=Sample(1802); invalid.acceleration.x=float.NaN;
            Require(!BrowserPoseMapper.IsValid(invalid),"NaN rejected");
            mapper.Reset(); Feed(mapper,Sample(1));
            for (int i=2;i<600;i++) Feed(mapper,Sample(i,.12f));
            Require(mapper.Offset.magnitude<.0001f,"small constant sensor bias does not move wand");
            var independent=new BrowserPoseMapper(); Feed(independent,Sample(1));
            for (int i=600;i<630;i++) Feed(mapper,Sample(i,3));
            Require(mapper.Offset.x>.05f && independent.Offset==Vector3.zero,"players do not share integrator state");
            for (int i=0;i<240;i++) mapper.Step(1f/60f,false);
            Require(mapper.Offset.magnitude<.001f,"tracking loss removes forcing");
            mapper.Recenter(Sample(630,20,56));
            Require(mapper.Offset==Vector3.zero && Quaternion.Angle(mapper.Rotation,Quaternion.identity)<.01f,"manual recenter");
            CheckBrowserReceiver();
            MotionDemoFirstPersonChecks.CheckLayout();
            Debug.Log($"BROWSER CONTROL CHECKS PASS: pure translation {moved:F4}; calibration, drift, bounds, gap, two players, browser-only packets, player isolation, reconnect, split-screen layout");
        }

        private static void CheckBrowserReceiver()
        {
            // Inactive objects keep tests off real UDP ports and do not edit saved scenes.
            var root=new GameObject("Browser control checks"); root.SetActive(false);
            var receiver=root.AddComponent<UdpReceiver>();
            var queue=(ConcurrentQueue<string>)typeof(UdpReceiver).GetField("receivedJson",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(receiver);
            var wand=new GameObject("P1 check wand"); wand.transform.SetParent(root.transform);
            var controller=wand.AddComponent<BrowserWandController>();
            controller.Configure(receiver,"P1",Color.cyan,30,null);
            var secondWand=new GameObject("P2 check wand"); secondWand.transform.SetParent(root.transform);
            var controller2=secondWand.AddComponent<BrowserWandController>();
            controller2.Configure(receiver,"P2",Color.red,31,null);
            void Send(MotionPacket p) { queue.Enqueue(JsonUtility.ToJson(p)); Call(receiver,"Update"); }
            void Frame() { Call(controller,"Update"); Call(controller2,"Update"); }
            try
            {
                foreach (var type in new[]{"ar-pose","motion","calibrate","player-status","cast"})
                {
                    var old=Sample(1); old.type=type; old.roomId="OLD"; Send(old);
                }
                var invalid=Sample(1); invalid.roomId="INVALID"; invalid.streamId=""; Send(invalid);
                Require(!receiver.TryGetSample("P1",out _) && receiver.ActiveRoomId=="","unsupported/invalid packets cannot adopt a room");
                Send(Sample(1,0,10));
                var p2=Sample(1,0,20,"phone2"); p2.playerId="P2"; Send(p2); Frame();
                Require(receiver.TryGetSample("P1",out var first) && receiver.TryGetSample("P2",out var second) && !ReferenceEquals(first,second),"receiver keeps independent players");
                Require(controller.IsConnected && controller2.IsConnected && receiver.ActiveRoomId=="WEB","both browser streams reach their visuals");
                Send(Sample(2,0,80)); Frame();
                Require(Quaternion.Angle(wand.transform.localRotation,Quaternion.identity)>1,"browser rotation reaches visible wand");
                Require(Quaternion.Angle(secondWand.transform.localRotation,Quaternion.identity)<.01f,"P1 rotation does not rotate P2");
                Require(controller.VirtualDisplacement.magnitude<.001f,"rotation alone does not translate the wand");
                var calibrated=Sample(3,20,80); calibrated.calibrationId=1; Send(calibrated); Frame();
                Require(controller.VirtualDisplacement.magnitude<.001f && Quaternion.Angle(wand.transform.localRotation,Quaternion.identity)<.01f,"phone calibration resets without a kick");
                Require(receiver.TryGetSample("P2",out second) && second.CalibrationId==0 && controller2.IsConnected,"P1 calibration leaves P2 live");
                Send(Sample(4,20,20)); // A newer sequence with an old calibration is still stale.
                Send(calibrated); // Duplicate.
                Require(first.LastSequence==3 && first.CalibrationId==1,"old calibration and duplicate samples ignored");
                first.LastReceivedRealtime=Time.realtimeSinceStartup-1; Frame();
                Require(!controller.IsConnected && controller2.IsConnected,"P1 timeout leaves P2 live");
                Send(Sample(0,20,120,"reconnected")); Frame();
                Require(controller.IsConnected && first.LastSequence==0,"new page session can restart its sequence");
                Require(controller.VirtualDisplacement.magnitude<.001f && Quaternion.Angle(wand.transform.localRotation,Quaternion.identity)<.01f,"reconnect does not inherit old velocity or orientation");
                Send(Sample(1,0,160,"reconnected")); Frame();
                controller.Recenter(); Frame();
                Require(controller.VirtualDisplacement.magnitude<.001f && Quaternion.Angle(wand.transform.localRotation,Quaternion.identity)<.01f,"desktop recenter survives the unchanged latest sample");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void Build()
        {
            Run();
            ShrinkingNoteChecks.Run();
            const string scene="Assets/Scenes/MotionMappingDemo.unity";
            if (!File.Exists(scene)) throw new Exception("Missing browser control scene: "+scene);
            var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Build/BrowserControl/RhythmWand.exe"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{scene},locationPathName=path,target=BuildTarget.StandaloneWindows64,
                options=BuildOptions.None
            });
            if (report.summary.result!=BuildResult.Succeeded) throw new Exception("Windows build failed: "+report.summary.result);
            Debug.Log("BROWSER CONTROL BUILD PASS: "+path);
        }
    }
}
