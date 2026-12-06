using System.Collections.Generic;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private bool aimSettingsOpen;
        private int aimPlayer, aimCalibrationStage=-1;
        private float aimStageStarted;
        private long aimCaptureSequence=-1;
        private string aimCalibrationStamp, aimMessage="方向不对时做动作方向校准；校准期间杖尖固定在起点，五步完成后才保存。";
        private readonly Quaternion[] aimCapturedPoses=new Quaternion[4];
        private readonly List<Quaternion> aimSamples=new List<Quaternion>();
        private static readonly string[] AimPoseLabels={"自然握持，手机停稳", "向左挥到舒适位置，停稳", "向右挥到舒适位置，停稳",
            "向上、向外挥到舒适位置，停稳", "向下挥到舒适位置，停稳"};

        private void OpenAimControls()
        {
            if(!integratedPresentation || timingSettingsOpen || state==Session.Reconnecting || state==Session.Countdown) return;
            PauseForSceneChange();aimSettingsOpen=true;aimPlayer=Mathf.Min(aimPlayer,playerCount-1);
        }
        private void CloseAimControls()
        {
            AimWand?.SetScreenAimTargetFrozen(false);
            if(aimCalibrationStage>=0) aimMessage="范围校准已取消，保留之前的范围。";
            aimCalibrationStage=-1;aimSettingsOpen=false;PlayerPrefs.Save();BreakHistory();DrainCast();
        }
        private BrowserWandController AimWand => inputs[aimPlayer] as BrowserWandController;
        private void StartAimCalibration()
        {
            AimWand?.SetScreenAimTargetFrozen(true);
            aimCalibrationStage=0;aimStageStarted=Time.unscaledTime;aimSamples.Clear();aimCaptureSequence=-1;
            aimCalibrationStamp=CalibrationStamp(aimPlayer);aimMessage="校准期间杖尖固定在屏幕起点；每步 5 秒，最后 1 秒停稳。保持手机前台，不要点手机回正。";
            Debug.Log("SCREEN_AIM_CALIBRATION P"+(aimPlayer+1)+" stage=0");
        }
        private void UpdateAimCalibration()
        {
            if(!aimSettingsOpen || aimCalibrationStage<0) return;
            var wand=AimWand;
            if(wand==null || !wand.IsConnected || !wand.TryGetLatestPacket(out var packet)) {
                wand?.SetScreenAimTargetFrozen(false);
                aimCalibrationStage=-1;aimMessage="连接中断，已取消校准并保留原范围。";return;
            }
            if(CalibrationStamp(aimPlayer)!=aimCalibrationStamp) {
                wand.SetScreenAimTargetFrozen(false);
                aimCalibrationStage=-1;aimMessage="手机回正或连接状态改变，本次未保存。重新开始后，请只按电脑提示做动作。";return;
            }
            float elapsed=Time.unscaledTime-aimStageStarted;
            if(elapsed>=4 && aimCaptureSequence!=packet.seq) {
                aimCaptureSequence=packet.seq;aimSamples.Add(wand.CalibratedRotation);
            }
            if(elapsed<5) return;
            if(aimSamples.Count<6 || !TryStableAimPose(aimSamples,out var pose)) {
                aimStageStarted=Time.unscaledTime;aimSamples.Clear();aimCaptureSequence=-1;
                aimMessage="这一步没有采到稳定姿态，再来一次；最后 1 秒请停住。";return;
            }
            if(aimCalibrationStage==0) {wand.Recenter();BreakHistory();}
            else aimCapturedPoses[aimCalibrationStage-1]=pose;
            aimCalibrationStage++;
            aimStageStarted=Time.unscaledTime;aimSamples.Clear();aimCaptureSequence=-1;
            if(aimCalibrationStage<=4) {
                aimMessage="从自然握姿做指定动作；保持握法不变，不要点手机回正。五步完成后自动保存。";
                Debug.Log("SCREEN_AIM_CALIBRATION P"+(aimPlayer+1)+" stage="+aimCalibrationStage);return;
            }
            aimCalibrationStage=-1;
            if(CalibratedScreenAim.TryCalibrate(aimCapturedPoses[0],aimCapturedPoses[1],aimCapturedPoses[2],aimCapturedPoses[3],
                out var profile,out var error)) {
                profile.horizontalSensitivity=wand.AimProfile.horizontalSensitivity;
                profile.verticalSensitivity=wand.AimProfile.verticalSensitivity;
                wand.SetAimProfile(profile);wand.SetScreenAimEnabled(true);wand.SetScreenAimTargetFrozen(false);PlayerPrefs.Save();BreakHistory();
                aimMessage="动作方向校准完成，已保存。回到自然握姿，试试四角；关闭后确认继续。";
                Debug.Log("SCREEN_AIM_CALIBRATION P"+(aimPlayer+1)+" stage=complete");
            } else {
                wand.SetScreenAimTargetFrozen(false);
                aimMessage="未应用新范围："+error;
            }
        }
        private static bool TryStableAimPose(List<Quaternion> samples,out Quaternion pose)
        {
            pose=Quaternion.identity;
            if(samples.Count==0) return false;
            var sum=Vector4.zero;var reference=samples[0];
            foreach(var q in samples) {
                float sign=Quaternion.Dot(q,reference)<0?-1:1;
                sum+=new Vector4(q.x,q.y,q.z,q.w)*sign;
            }
            if(sum.sqrMagnitude<.0001f)return false;
            sum.Normalize();pose=new Quaternion(sum.x,sum.y,sum.z,sum.w);
            foreach(var q in samples) if(Quaternion.Angle(q,pose)>5)return false;
            return true;
        }

        private void DrawAimControls(Color gold,Color soft,GUIStyle button)
        {
            Fill(new Rect(280,215,1040,550),new Color(.035f,.025f,.075f,.60f));
            var wand=AimWand;
            if(wand==null) {aimSettingsOpen=false;return;}
            button=new GUIStyle(button);
            button.normal.textColor=gold;
            button.hover.textColor=new Color(1f,.88f,.58f);
            button.active.textColor=new Color(.86f,.68f,.35f);
            button.focused.textColor=button.hover.textColor;
            var backgroundColor=GUI.backgroundColor;
            GUI.backgroundColor=new Color(.72f,.63f,.86f,backgroundColor.a);
            GUI.Label(new Rect(310,232,690,40),"魔杖瞄准 · P"+(aimPlayer+1)+
                (wand.AimProfile.calibrated?" · 已保存动作方向":" · 默认方向（尚未完成校准）"),TextStyle(24,gold));
            GUI.enabled=aimCalibrationStage<0;
            for(int p=0;p<playerCount;p++) {
                if(GUI.Button(new Rect(1080+p*100,235,90,35),"P"+(p+1),button)) {aimPlayer=p;aimMessage="已切换玩家；两人的设置分别保存。";}
            }
            GUI.Label(new Rect(310,280,970,36),"校准期间杖尖固定在默认起点，避免模型离屏；回正只记录中立握姿。",TextStyle(20,soft));
            if(GUI.Button(new Rect(310,325,290,40),wand.ScreenAimEnabled?"当前：新瞄准 → 切回原控制":"当前：原控制 → 试用新瞄准",button)) {
                wand.SetScreenAimEnabled(!wand.ScreenAimEnabled);BreakHistory();DrainCast();
            }
            if(GUI.Button(new Rect(620,325,180,40),"回正 P"+(aimPlayer+1),button)) Calibrate(aimPlayer);
            var profile=wand.AimProfile;
            GUI.enabled=aimCalibrationStage<0 && wand.ScreenAimEnabled;
            float horizontal=AimSlider("左右灵敏度",profile.horizontalSensitivity,385,gold,button);
            float vertical=AimSlider("上下灵敏度",profile.verticalSensitivity,445,gold,button);
            if(Mathf.Abs(horizontal-profile.horizontalSensitivity)>.001f || Mathf.Abs(vertical-profile.verticalSensitivity)>.001f)
                wand.SetAimSensitivity(horizontal,vertical);
            GUI.enabled=aimCalibrationStage<0 && wand.IsConnected && wand.ScreenAimEnabled;
            if(GUI.Button(new Rect(310,510,245,40),"动作方向校准（25 秒）",button)) StartAimCalibration();
            if(!wand.ScreenAimEnabled) {
                GUI.enabled=aimCalibrationStage<0;
                GUI.Label(new Rect(565,510,260,40),"请先启用新瞄准，再校准动作方向。",TextStyle(17,soft));
            }
            GUI.enabled=aimCalibrationStage<0;
            if(GUI.Button(new Rect(570,510,230,40),"恢复默认瞄准范围",button)) {
                wand.SetAimProfile(new ScreenAimProfile());aimMessage="已恢复默认范围；可按实际握姿重新校准。";BreakHistory();
            }
            GUI.enabled=aimCalibrationStage<0 && wand.ScreenAimEnabled;
            if(GUI.Button(new Rect(310,558,238,36),wand.NaturalRotation?"自然旋转：开":"自然旋转：关",button))
                wand.SetNaturalRotation(!wand.NaturalRotation);
            if(GUI.Button(new Rect(562,558,238,36),wand.JitterSmoothing?"轻微抑抖：开":"轻微抑抖：关",button)) {
                wand.SetJitterSmoothing(!wand.JitterSmoothing);BreakHistory();DrainCast();
            }
            GUI.enabled=aimCalibrationStage<0;
            if(aimCalibrationStage>=0) {
                int remaining=Mathf.Max(1,Mathf.CeilToInt(5-(Time.unscaledTime-aimStageStarted)));
                GUI.Label(new Rect(310,597,500,37),$"{aimCalibrationStage+1}/5  {AimPoseLabels[aimCalibrationStage]}  {remaining}",TextStyle(23,gold));
            } else GUI.Label(new Rect(310,600,500,32),wand.StabilityStatus,TextStyle(18,soft));
            var hint=TextStyle(20,soft);hint.wordWrap=true;
            GUI.Label(new Rect(310,640,500,70),aimMessage,hint);
            GUI.enabled=true;
            if(aimCalibrationStage>=0 && GUI.Button(new Rect(830,705,220,37),"取消本次范围校准",button)) {
                AimWand?.SetScreenAimTargetFrozen(false);
                aimCalibrationStage=-1;aimMessage="已取消，保留之前的范围。";
            }
            if(GUI.Button(new Rect(1100,705,180,37),"关闭设置 F1",button)) CloseAimControls();
            GUI.backgroundColor=backgroundColor;
            DrawAimPreview(wand,gold,soft);
        }
        private float AimSlider(string label,float value,float y,Color gold,GUIStyle button)
        {
            GUI.Label(new Rect(310,y,240,36),$"{label}  {value:0.00}",TextStyle(23,gold));
            if(GUI.Button(new Rect(550,y,38,32),"−",button))value-=.05f;
            value=GUI.HorizontalSlider(new Rect(600,y+14,145,18),value,.5f,1.6f);
            if(GUI.Button(new Rect(760,y,38,32),"+",button))value+=.05f;
            return Mathf.Clamp(Mathf.Round(value*20)/20,.5f,1.6f);
        }
        private void DrawAimPreview(BrowserWandController wand,Color gold,Color soft)
        {
            var area=new Rect(850,352,420,270);
            Fill(area,new Color(.07f,.05f,.12f));
            GUI.Label(new Rect(850,320,420,32),"实际杖尖（白点为默认起点，金点为谱面边界）",TextStyle(20,gold,true));
            Fill(new Rect(area.x,area.y,area.width,2),soft);
            Fill(new Rect(area.x,area.yMax-2,area.width,2),soft);
            Fill(new Rect(area.x,area.y,2,area.height),soft);
            Fill(new Rect(area.xMax-2,area.y,2,area.height),soft);
            Fill(new Rect(area.center.x,area.y,1,area.height),new Color(.4f,.3f,.5f));
            Fill(new Rect(area.x,area.center.y,area.width,1),new Color(.4f,.3f,.5f));
            foreach(float x in new[]{.275f,.725f}) foreach(float y in new[]{.32f,.7f})
                Fill(new Rect(area.x+x*area.width-5,area.y+(1-y)*area.height-5,10,10),gold);
            var anchor=wand.ScreenAimAnchor;
            Fill(new Rect(area.x+anchor.x*area.width-6,area.y+(1-anchor.y)*area.height-6,12,12),Color.white);
            var tip=cameras[aimPlayer].WorldToViewportPoint(wand.WandTipWorldPosition);
            if(tip.z>0 && wand.IsConnected) {
                float x=area.x+Mathf.Clamp01(tip.x)*area.width,y=area.y+(1-Mathf.Clamp01(tip.y))*area.height;
                Fill(new Rect(x-5,y-5,10,10),new Color(.5f,1,1));
            }
            GUI.Label(new Rect(850,635,420,52),wand.IsConnected?"青色：可见杖尖，判定也使用这个位置\n可尝试上下左右，再回到默认手部起点。":"等待手机连接；连接后可以预览。",TextStyle(19,soft,true));
        }
    }
}
