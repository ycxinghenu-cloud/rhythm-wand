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
        public event Action<string> ResultsReady;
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
            if (state == Session.Finished && !Application.isEditor) return;
            // Use the same UI event path as the settings buttons. This also works
            // with native injected keys where the raw Input System has no event.
            if(Event.current.type==EventType.KeyDown &&
                (Event.current.keyCode==KeyCode.F1 || (aimSettingsOpen && Event.current.keyCode==KeyCode.Escape))) {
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
            Fill(new Rect(0,835,1600,65),new Color(.025f,.018f,.055f,.9f));
            GUI.Label(new Rect(20,835,1560,23),StateHint(),TextStyle(18,gold,true));
            const float y = 860, w = 212, h = 34, step = 224;
            GUI.enabled=enabled&&!aimSettingsOpen&&chart!=null&&state!=Session.Countdown&&
                (state==Session.Playing||AllInputsAvailable());
            if(GUI.Button(new Rect(22,y,w,h),state==Session.Playing?"暂停":state==Session.Paused||state==Session.Reconnecting?ContinueLabel:"开始本轮",button)) PrimaryAction();
            GUI.enabled=enabled&&!aimSettingsOpen;
            if(GUI.Button(new Rect(22+step,y,w,h),"校准 P1",button)) Calibrate(0);
            GUI.enabled=enabled&&!aimSettingsOpen&&state!=Session.Countdown&&state!=Session.Reconnecting;
            if(GUI.Button(new Rect(22+2*step,y,w,h),"瞄准设置 F1",button)) OpenAimControls();
            GUI.enabled=enabled&&!aimSettingsOpen;
            if(GUI.Button(new Rect(22+3*step,y,w,h),"重载谱面",button)) ReloadChart();
            if(GUI.Button(new Rect(22+4*step,y,w,h),"结算",button)&&chart!=null) Finish("已结束本轮");
            if(GUI.Button(new Rect(22+5*step,y,w,h),"返回选曲",button)) {PauseForSceneChange();ReturnRequested?.Invoke();}
            if(GUI.Button(new Rect(22+6*step,y,w,h),"返回主菜单",button)) {PauseForSceneChange();MainMenuRequested?.Invoke();}
            GUI.enabled=enabled;
            if(aimSettingsOpen) DrawAimControls(gold,soft,button);
            GUI.color=color;GUI.matrix=matrix;GUI.enabled=enabled;
        }
    }
}
