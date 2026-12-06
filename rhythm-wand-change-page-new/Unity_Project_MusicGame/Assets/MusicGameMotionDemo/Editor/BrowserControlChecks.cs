using System;
using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using MusicGame.MotionDemo.Notes;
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
        public static void Run() => Run(true);
        public static void Run(bool validateLegacyChartReach)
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
            CheckMovementDirections();
            CheckSampleContinuity();
            CheckGripAssistance();
            CheckBrowserReceiver();
            MotionDemoFirstPersonChecks.CheckLayout(validateLegacyChartReach);
            Debug.Log($"BROWSER CONTROL CHECKS PASS: pure translation {moved:F4}; original relative rotation, assisted upward/diagonal reach, repeated swing return, calibration, bounds, gap, two players, browser-only packets, player isolation, reconnect, split-screen layout");
        }

        private static void CheckMovementDirections()
        {
            // Regression against rhythm-wand's device-relative calibration, including
            // non-commuting pitch/roll/heading changes which the level-frame version changed.
            foreach(var neutral in new[]{new Vector3(30,65,10),new Vector3(350,80,-15),new Vector3(120,45,20)})
            {
                var mapper=new BrowserPoseMapper();
                MotionPacket Pose(int seq,float pitch,float roll,float heading)
                {
                    var p=Sample(seq,0,pitch);p.gamma=roll;p.alpha=heading;return p;
                }
                Feed(mapper,Pose(1,neutral.y,neutral.z,neutral.x));
                var initial=BrowserPoseMapper.ToUnity(neutral.x,neutral.y,neutral.z);
                Feed(mapper,Pose(2,neutral.y+15,neutral.z-20,neutral.x+7));
                var expected=Quaternion.Inverse(initial)*BrowserPoseMapper.ToUnity(neutral.x+7,neutral.y+15,neutral.z-20);
                Require(Quaternion.Angle(mapper.Rotation,expected)<.05f,"original calibrated relative rotation preserved");
                Feed(mapper,Pose(3,neutral.y,neutral.z,neutral.x));
                Require(Quaternion.Angle(mapper.Rotation,Quaternion.identity)<.05f,"returning to calibrated pose returns to upright");
            }
            var raised=new BrowserPoseMapper();Feed(raised,Sample(1,0,70));
            float Height(BrowserPoseMapper mapper)
            {
                var tip=new Vector3(0,-.43f,1.55f)+mapper.Offset+
                    BrowserWandController.GripAssist(mapper.Rotation,new Vector2(.15f,.25f))+mapper.Rotation*Vector3.up*.64f;
                return tip.y/tip.z;
            }
            float before=Height(raised);Feed(raised,Sample(2,0,85));
            Require(Height(raised)>before+.03f && Height(raised)<before+.07f,
                "small upward pitch retains a modest lift without the prior excessive boost");
            raised.Reset();Feed(raised,Sample(1,0,70));
            for(int i=2;i<=19;i++) {var p=Sample(i,0,70);p.acceleration.y=2;Feed(raised,p);}
            Require(raised.Offset.y>.025f && Height(raised)>before,"phone-up along calibrated screen-top moves grip and tip up");

            // Repeated swings must return rather than integrate an ever-growing offset.
            var repeat=new BrowserPoseMapper();Feed(repeat,Sample(1,0,70));int seq=2;
            for(int cycle=0;cycle<12;cycle++)
            {
                for(int step=0;step<24;step++)
                {
                    float wave=Mathf.Sin(step*Mathf.PI/23);
                    var p=Sample(seq++,wave*2,70+wave*20);
                    p.gamma=wave*12;p.acceleration.y=step<12?3:-3;Feed(repeat,p);
                }
                for(int still=0;still<180;still++) Feed(repeat,Sample(seq++,0,70));
                Require(repeat.Offset.magnitude<.002f && repeat.Velocity.magnitude<.01f &&
                    Quaternion.Angle(repeat.Rotation,Quaternion.identity)<.05f,"repeated swing settles without accumulated pose drift: "+cycle);
            }
        }

        private static void CheckGripAssistance()
        {
            var reach=new Vector2(.15f,.25f);
            var origin=BrowserPoseMapper.ToUnity(0,55,0);
            Vector3 Tip(Quaternion q) => new Vector3(0,-.43f,1.55f)+
                BrowserWandController.GripAssist(q,reach)+q*Vector3.up*.64f;
            Require(BrowserWandController.GripAssist(Quaternion.identity,reach)==Vector3.zero,
                "neutral pose does not acquire an assisted offset");
            float restingHeight=Tip(Quaternion.identity).y/Tip(Quaternion.identity).z;
            float lastHeight=restingHeight;
            foreach(float pitch in new[]{10f,20f,30f,40f,50f})
            {
                var q=Quaternion.Inverse(origin)*BrowserPoseMapper.ToUnity(0,55+pitch,0);
                var tip=Tip(q);float height=tip.y/tip.z;
                Require(height>restingHeight,"raised phone keeps the tip above its resting height: "+pitch);
                if (pitch<=30) Require(height>lastHeight,"small upward pitch steadily lifts the tip: "+pitch);
                lastHeight=height;
            }
            foreach(float heading in new[]{-40f,-20f,20f,40f})
                foreach(float pitch in new[]{15f,30f,45f})
                {
                    var q=Quaternion.Inverse(origin)*BrowserPoseMapper.ToUnity(heading,55+pitch,0);
                    var tip=Tip(q);
                    Require(tip.x*heading<0,"diagonal reach does not reverse at an upright phone pose");
                    Require(tip.y/tip.z>Tip(Quaternion.identity).y/Tip(Quaternion.identity).z,
                        "diagonal upward reach stays above resting tip");
                }
            // Real capture: the top-edge projection became slightly rightward in
            // this steep pose. The grip assist retains the leftward reach instead.
            var capturedOrigin=BrowserPoseMapper.ToUnity(356,55.2f,-4.9f);
            var captured=Quaternion.Inverse(capturedOrigin)*BrowserPoseMapper.ToUnity(358.3f,110.85f,68.06f);
            Require(Tip(captured).x<0,"reduced assistance retains the leftward sign of the captured steep pose");
            var a=BrowserWandController.GripAssist(BrowserPoseMapper.ToUnity(20,70,89.9f),reach);
            var b=BrowserWandController.GripAssist(BrowserPoseMapper.ToUnity(200,110,-89.9f),reach);
            Require(Vector3.Distance(a,b)<.005f,"Euler representation changes do not jump the assisted grip");
            for(int i=-180;i<=180;i+=5)
            {
                var assist=BrowserWandController.GripAssist(Quaternion.Euler(i,i*.7f,i*.3f),reach);
                Require(Mathf.Abs(assist.x)<=.1501f && Mathf.Abs(assist.y)<=.2501f && assist.z==0,
                    "assistance remains bounded without accumulating displacement");
            }
        }

        private static void CheckSampleContinuity()
        {
            var mapper=new BrowserPoseMapper();Feed(mapper,Sample(1));
            for(int i=2;i<=18;i++) { var p=Sample(i,-2);p.acceleration.y=2;Feed(mapper,p); }
            var before=mapper.Offset;
            Require(before.x<-.025f && before.y>.025f,"diagonal acceleration moves left and up");
            var shortGap=Sample(19,-80);shortGap.sampleTime=.6;shortGap.acceleration.y=-80;
            mapper.Sample(shortGap);
            Require(Vector3.Distance(before,mapper.Offset)<.0001f && mapper.Velocity==Vector3.zero,
                "brief packet gap preserves hand position without replaying a stale impulse");
            mapper.Step(1f/60f,true);
            Require(mapper.Offset.x<0 && mapper.Offset.y>0 && Vector3.Distance(before,mapper.Offset)<.01f,
                "left-up offset returns smoothly after a brief packet gap");
            before=mapper.Offset;mapper.Step(.3f,true);
            Require(Vector3.Distance(before,mapper.Offset)<.0001f,"brief slow frame does not snap to centre");
            var earlier=Sample(20,50);earlier.sampleTime=.59;mapper.Sample(earlier);
            Require(Vector3.Distance(before,mapper.Offset)<.0001f,"reversed sample timestamp is ignored");
            for(int i=0;i<240;i++) mapper.Step(1f/60f,false);
            Require(mapper.Offset.magnitude<.001f,"gap recovery still settles instead of drifting");
            // Equivalent device Euler representations around the +/-90 roll boundary.
            Require(Quaternion.Angle(BrowserPoseMapper.ToUnity(20,70,89.9f),
                BrowserPoseMapper.ToUnity(200,110,-89.9f))<.25f,"equivalent Euler axes do not reverse the wand");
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
            var customPrefab=new GameObject("Custom wand prefab check");
            var customTip=new GameObject("WandAxisTip");
            customTip.transform.SetParent(customPrefab.transform,false);
            customTip.transform.localPosition=new Vector3(.1f,.64f,0);
            var mirroredWand=new GameObject("Mirrored custom wand check");mirroredWand.transform.SetParent(root.transform);
            var mirroredController=mirroredWand.AddComponent<BrowserWandController>();
            mirroredController.Configure(receiver,"P2",Color.red,31,null,customPrefab,true);
            var mirroredTip=mirroredWand.transform.InverseTransformPoint(mirroredController.WandTipWorldPosition);
            Require(mirroredTip.x<-.09f && Mathf.Abs(mirroredTip.y-.64f)<.001f,
                "mirrored custom wand reflects its tip across local X without changing wand length");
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
                Require(Quaternion.Angle(wand.transform.localRotation,BrowserWandController.NeutralWandRotation)>1,"browser rotation reaches visible wand");
                Require(Quaternion.Angle(secondWand.transform.localRotation,BrowserWandController.NeutralWandRotation)<.01f,"P1 rotation does not rotate P2");
                Require(controller.VirtualDisplacement.y>0,"upward pitch reaches the visible grip assist");
                var calibrated=Sample(3,20,80); calibrated.calibrationId=1; Send(calibrated); Frame();
                Require(controller.VirtualDisplacement.magnitude<.001f && Quaternion.Angle(wand.transform.localRotation,BrowserWandController.NeutralWandRotation)<.01f,"phone calibration resets without a kick");
                Require(receiver.TryGetSample("P2",out second) && second.CalibrationId==0 && controller2.IsConnected,"P1 calibration leaves P2 live");
                Send(Sample(4,20,20)); // A newer sequence with an old calibration is still stale.
                Send(calibrated); // Duplicate.
                Require(first.LastSequence==3 && first.CalibrationId==1,"old calibration and duplicate samples ignored");
                first.LastReceivedRealtime=Time.unscaledTime-1; Frame();
                Require(!controller.IsConnected && controller2.IsConnected,"P1 timeout leaves P2 live");
                Send(Sample(0,20,120,"reconnected")); Frame();
                Require(controller.IsConnected && first.LastSequence==0,"new page session can restart its sequence");
                Require(controller.VirtualDisplacement.magnitude<.001f && Quaternion.Angle(wand.transform.localRotation,BrowserWandController.NeutralWandRotation)<.01f,"reconnect does not inherit old velocity or orientation");
                Send(Sample(1,0,160,"reconnected")); Frame();
                controller.Recenter(); Frame();
                Require(controller.VirtualDisplacement.magnitude<.001f && Quaternion.Angle(wand.transform.localRotation,BrowserWandController.NeutralWandRotation)<.01f,"desktop recenter survives the unchanged latest sample");
                CheckRoundRecovery(root,controller,controller2,first,second,Send);
            }
            finally { UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(customPrefab); }
        }

        private static void CheckRoundRecovery(GameObject root, BrowserWandController p1, BrowserWandController p2,
            PlayerMotionSample first, PlayerMotionSample second, Action<MotionPacket> send)
        {
            var game=root.AddComponent<ShrinkingNoteGame>();
            game.LoadChart(new NoteChart {notes=new[]{new NoteDefinition {id="a",appearTime=1,hitTime=2}}}, new PracticeNoteClock());
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            var type=typeof(ShrinkingNoteGame);
            var state=type.GetField("state",flags);
            string State()=>state.GetValue(game).ToString();
            string Label()=>(string)type.GetProperty("ContinueLabel",flags).GetValue(game);
            var inputs=(IMotionGestureSource[])type.GetField("inputs",flags).GetValue(game);
            var frames=(NoteInput[])type.GetField("frameInputs",flags).GetValue(game);
            inputs[0]=p1;inputs[1]=p2;
            var tick=type.GetMethod("UpdateConnectionRecovery",flags);
            void Frame(double time)
            {
                frames[0]=new NoteInput(Vector2.zero,p1.IsConnected);
                frames[1]=new NoteInput(Vector2.zero,p2.IsConnected);
                tick.Invoke(game,new object[]{time});
            }
            var now=Time.realtimeSinceStartupAsDouble;
            var round=game.GetScoreSnapshot(0).RoundId;
            state.SetValue(game,Enum.Parse(state.FieldType,"Playing"));
            second.LastReceivedRealtime=Time.unscaledTime-1;
            Frame(now);
            Require(State()=="Playing","solo ignores stale P2");
            first.LastReceivedRealtime=Time.unscaledTime-1;Frame(now);
            Call(game,"PrimaryAction");
            Require(State()=="Reconnecting","missing required pose blocks confirmation");
            var explicitCalibration=Sample(2,0,160,"reconnected");explicitCalibration.calibrationId=1;
            send(explicitCalibration);Frame(now+.2);
            Require(Label()=="确认继续","explicit phone calibration on the first recovered packet is retained");
            Call(game,"PrimaryAction");Frame(now+60.1);
            Require(State()=="Countdown","a confirmed countdown may cross the old recovery deadline");
            type.GetField("playerCount",flags).SetValue(game,2);
            first.LastReceivedRealtime=Time.unscaledTime-1;Frame(now+61);
            var replacement=Sample(0,0,45,"new-P1");send(replacement);Frame(now+61.2);
            Call(game,"PrimaryAction");Require(State()=="Reconnecting","dual waits for both seats");
            var other=Sample(0,0,90,"new-P2");other.playerId="P2";send(other);Frame(now+61.3);
            Require(Label()=="校准并继续","fresh replacement streams can confirm and recenter");
            Call(game,"PrimaryAction");
            Require(State()=="Countdown" && game.GetScoreSnapshot(0).RoundId==round,"one click resumes the same round");
            first.LastReceivedRealtime=Time.unscaledTime-1;Frame(now+65);Frame(now+125);
            Require(State()=="Finished" && !game.GetScoreSnapshot(0).Completed,"unconfirmed interruption still expires");
            Debug.Log("ROUND RECOVERY CHECKS PASS: same-stream calibration, new streams, dual seats, confirm, countdown, timeout");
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
