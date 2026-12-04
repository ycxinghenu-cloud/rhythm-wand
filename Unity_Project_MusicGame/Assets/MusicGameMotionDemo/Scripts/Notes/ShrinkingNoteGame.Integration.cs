using System;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private bool integratedPresentation;
        public event Action<int> SceneSelected;
        public event Action ReturnRequested;
        public event Action MainMenuRequested;
        public int GetCombo(int player) => scores[player].Combo;
        public NoteKind KindOf(string id)
        {
            foreach(var note in chart.notes) if(note.id==id) return note.kind;
            return NoteKind.Normal;
        }
        public NoteDefinition DefinitionOf(string id)
        {
            if(chart!=null) foreach(var note in chart.notes) if(note.id==id) return note.Copy();
            return null;
        }
        public void ConfigurePresentation(int players)
        {
            integratedPresentation=true;playerCount=Mathf.Clamp(players,1,2);
            for(int p=0;p<2;p++) {
                panels[p].gameObject.SetActive(p<playerCount);
                var viewport=cameras[p].rect;
                panels[p].anchorMin=viewport.min;panels[p].anchorMax=viewport.max;
                panels[p].offsetMin=panels[p].offsetMax=Vector2.zero;
            }
        }
        public void PauseForSceneChange()
        {
            clock?.SetPaused(true);BreakHistory();
            if(state==Session.Playing||state==Session.Countdown) state=Session.Paused;
        }
        private void DrawIntegratedGui()
        {
            if(state==Session.Finished) {DrawIntegratedResultGui();return;}
            // Use the same UI event path as the settings buttons. This also works
            // with native injected keys where the raw Input System has no event.
            if(Event.current.type==EventType.KeyDown &&
                (Event.current.keyCode==KeyCode.F4 || (aimSettingsOpen && Event.current.keyCode==KeyCode.Escape))) {
                if(aimSettingsOpen) CloseAimControls();else OpenAimControls();
                Event.current.Use();
            }
            var matrix=GUI.matrix;var color=GUI.color;var enabled=GUI.enabled;
            GUI.matrix=Matrix4x4.Scale(new Vector3(Screen.width/1600f,Screen.height/900f,1));
            var gold=new Color(.94f,.79f,.48f);var soft=new Color(.83f,.81f,.88f);
            var button=new GUIStyle(GUI.skin.button){font=chineseFont,fontSize=21};
            for(int p=0;p<playerCount;p++) {
                float x=cameras[p].rect.x*1600;
                GUI.Label(new Rect(x+24,175,710,32),"P"+(p+1)+"  "+(mousePreview?"鼠标测试":inputs[p]?.IsConnected==true?"动作已连接":"等待手机连接")+"  ·  "+lastResults[p],TextStyle(24,gold,richText:true));
                if(chart!=null) DrawNoteLabels(p);
            }
            Fill(new Rect(0,774,1600,126),new Color(.025f,.018f,.055f,.9f));
            GUI.Label(new Rect(20,777,1560,28),StateHint(),TextStyle(21,gold,true));
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen&&chart!=null&&state!=Session.Countdown&&
                (state==Session.Playing||(state==Session.Reconnecting?ReadyToResume():AllInputsAvailable()));
            if(GUI.Button(new Rect(20,813,164,36),state==Session.Playing?"暂停":state==Session.Paused||state==Session.Reconnecting?"确认继续":"开始本轮",button)) PrimaryAction();
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen;
            if(GUI.Button(new Rect(194,813,128,36),"校准 P1",button)) Calibrate(0);
            if(playerCount==2 && GUI.Button(new Rect(332,813,128,36),"校准 P2",button)) Calibrate(1);
            if(GUI.Button(new Rect(470,813,160,36),mousePreview?"切回手机":"鼠标测试 F2",button)) ToggleMouse();
            if(GUI.Button(new Rect(640,813,140,36),"扫码页面",button)) Application.OpenURL(PveNotesIntegration.PairPageUrl);
            if(GUI.Button(new Rect(790,813,140,36),"重载谱面",button)) ReloadChart();
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen&&state!=Session.Countdown&&state!=Session.Reconnecting;
            if(GUI.Button(new Rect(940,813,140,36),"判定设置",button)) {
                SetPaused(true);draftWindows=JudgementWindows;timingSettingsError="";timingSettingsOpen=true;
            }
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen;
            if(GUI.Button(new Rect(1090,813,140,36),"结束本轮",button)&&chart!=null) Finish("已结束本轮");
            if(GUI.Button(new Rect(1240,813,150,36),"返回选曲",button)) {PauseForSceneChange();ReturnRequested?.Invoke();}
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen&&state!=Session.Countdown&&state!=Session.Reconnecting;
            if(GUI.Button(new Rect(1400,813,180,36),"瞄准设置 F4",button)) OpenAimControls();
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen;
            GUI.Label(new Rect(20,858,240,30),$"缩圈：{approachSeconds:0.0} 秒",TextStyle(21,gold));
            float duration=GUI.HorizontalSlider(new Rect(220,872,210,18),approachSeconds,.4f,2f);
            duration=Mathf.Clamp(Mathf.Round(duration*10)/10,.4f,2f);
            if(Mathf.Abs(duration-approachSeconds)>.001f) SetApproachSeconds(duration);
            GUI.Label(new Rect(460,854,610,42),"粉色 CAST：杖尖入圈＋手机点释放\n普通圈：杖尖入圈；两种均按时间分级",TextStyle(18,soft));
            string[] scenes={"礼堂","禁林","密室","石桥"};
            GUI.enabled=enabled&&!timingSettingsOpen&&!aimSettingsOpen&&state!=Session.Reconnecting;
            for(int i=0;i<4;i++) if(GUI.Button(new Rect(1100+i*120,858,110,31),scenes[i],button)) {
                PauseForSceneChange();SceneSelected?.Invoke(i);
            }
            GUI.enabled=enabled;
            if(timingSettingsOpen) DrawTimingSettings(gold,soft,button);
            if(aimSettingsOpen) DrawAimControls(gold,soft,button);
            GUI.color=color;GUI.matrix=matrix;GUI.enabled=enabled;
        }
    }
}
