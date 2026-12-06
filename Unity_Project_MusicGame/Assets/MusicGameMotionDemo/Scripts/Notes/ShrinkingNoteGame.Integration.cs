using System;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private bool integratedPresentation;
        private bool pauseMenuOpen;
        private Texture2D sortingHat, pauseParchment;
        private Font pauseMenuFont;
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
            sortingHat=Resources.Load<Texture2D>("BattleUI/SortingHat");
            pauseParchment=Resources.Load<Texture2D>("BattleUI/PauseParchment");
            if(!pauseMenuFont) pauseMenuFont=Font.CreateDynamicFontFromOSFont(new[]{"STXingkai","STKaiti","KaiTi","SimKai","SimSun"},36);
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
            if(Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Escape && pauseMenuOpen && !aimSettingsOpen) {
                pauseMenuOpen=false;Event.current.Use();
            }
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
            var button=new GUIStyle(GUI.skin.button){font=pauseMenuFont,fontSize=21};
            var primaryButton=new GUIStyle(button);
            primaryButton.normal.textColor=gold;
            primaryButton.hover.textColor=new Color(1f,.88f,.58f);
            primaryButton.active.textColor=new Color(.86f,.68f,.35f);
            primaryButton.focused.textColor=primaryButton.hover.textColor;
            for(int p=0;p<playerCount;p++) {
                float x=cameras[p].rect.x*1600;
                GUI.Label(new Rect(x+24,175,710,32),"P"+(p+1)+"  "+(mousePreview?"鼠标测试":inputs[p]?.IsConnected==true?"动作已连接":"等待手机连接")+"  ·  "+lastResults[p],IntegratedTextStyle(24,gold,richText:true));
                if(chart!=null) DrawNoteLabels(p);
            }
            GUI.Label(new Rect(210,805,1180,30),StateHint(),IntegratedTextStyle(18,gold,true));
            GUI.enabled=enabled&&!aimSettingsOpen&&!pauseMenuOpen&&chart!=null&&
                state!=Session.Countdown&&state!=Session.Playing&&AllInputsAvailable();
            var backgroundColor=GUI.backgroundColor;
            GUI.backgroundColor=new Color(.72f,.63f,.86f,.42f);
            if(GUI.Button(new Rect(694,850,212,38),state==Session.Paused||state==Session.Reconnecting?ContinueLabel:"开始本轮",primaryButton)) PrimaryAction();
            GUI.backgroundColor=backgroundColor;
            GUI.enabled=enabled&&!aimSettingsOpen&&!pauseMenuOpen&&state!=Session.Countdown;
            var hatRect=new Rect(54,766,104,104);
            if(GUI.Button(hatRect,new GUIContent("", "菜单"),GUIStyle.none)) OpenPauseMenu();
            if(sortingHat) GUI.DrawTexture(hatRect,sortingHat,ScaleMode.ScaleToFit,true);
            GUI.Label(new Rect(24,870,164,24),"菜单",IntegratedTextStyle(18,gold,true));
            GUI.enabled=enabled;
            if(pauseMenuOpen && !aimSettingsOpen) DrawPauseMenu();
            GUI.enabled=enabled;
            if(aimSettingsOpen) DrawAimControls(gold,soft,button);
            GUI.color=color;GUI.matrix=matrix;GUI.enabled=enabled;
        }

        private GUIStyle IntegratedTextStyle(int size,Color color,bool center=false,bool richText=false)
        {
            return new GUIStyle(GUI.skin.label) {
                font=pauseMenuFont,fontSize=size,richText=richText,
                alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft,
                normal={textColor=color}
            };
        }

        // AI辅助：从队友分支移植分院帽菜单，沿用本局的暂停和继续操作，关闭菜单后仍须手动继续。
        private void OpenPauseMenu()
        {
            if(state==Session.Countdown) return;
            // The original pause button calls PrimaryAction while playing.
            // Do not toggle an already-paused round back into play.
            if(state==Session.Playing) PrimaryAction();
            pauseMenuOpen=true;
        }

        private void DrawPauseMenu()
        {
            Fill(new Rect(0,0,1600,900),new Color(0,0,0,.55f));
            var paper=new Rect(360,125,880,650);
            if(pauseParchment) GUI.DrawTexture(paper,pauseParchment,ScaleMode.StretchToFill,true);
            else Fill(paper,new Color(.86f,.73f,.51f));
            var ink=new Color(.27f,.15f,.07f);
            var title=new GUIStyle(GUI.skin.label){font=pauseMenuFont,fontSize=44,alignment=TextAnchor.MiddleCenter,normal={textColor=ink}};
            GUI.Label(new Rect(480,190,640,65),"暂歇片刻",title);
            var text=new GUIStyle(GUIStyle.none){font=pauseMenuFont,fontSize=32,alignment=TextAnchor.MiddleCenter};
            text.normal.textColor=ink;text.hover.textColor=new Color(.60f,.28f,.08f);
            text.active.textColor=new Color(.38f,.12f,.04f);text.focused.textColor=text.hover.textColor;
            if(GUI.Button(new Rect(1120,170,60,50),"×",text)) pauseMenuOpen=false;
            if(GUI.Button(new Rect(470,300,300,62),"校准 P1",text)) Calibrate(0);
            GUI.enabled=state!=Session.Countdown&&state!=Session.Reconnecting;
            if(GUI.Button(new Rect(830,300,300,62),"瞄准设置 F1",text)) OpenAimControls();
            GUI.enabled=true;
            if(GUI.Button(new Rect(470,410,300,62),"重载谱面",text)) {ReloadChart();pauseMenuOpen=false;}
            GUI.enabled=chart!=null;
            if(GUI.Button(new Rect(830,410,300,62),"结算",text)) {pauseMenuOpen=false;Finish("已结束本轮");}
            GUI.enabled=true;
            if(GUI.Button(new Rect(470,520,300,62),"返回选曲",text)) {pauseMenuOpen=false;PauseForSceneChange();ReturnRequested?.Invoke();}
            if(GUI.Button(new Rect(830,520,300,62),"返回主菜单",text)) {pauseMenuOpen=false;PauseForSceneChange();MainMenuRequested?.Invoke();}
            GUI.enabled=chart!=null&&state!=Session.Countdown&&AllInputsAvailable();
            if(GUI.Button(new Rect(650,640,300,62),state==Session.Paused||state==Session.Reconnecting?ContinueLabel:"开始本轮",text)) {pauseMenuOpen=false;PrimaryAction();}
            GUI.enabled=true;
        }
    }
}
