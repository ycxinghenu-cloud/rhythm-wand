using System;
using System.Collections.Generic;
using System.IO;
using MusicGame.MotionDemo.Notes;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    /// <summary>Small local authoring tool; stores the same public JSON chart consumed by builds.</summary>
    public sealed class NoteLayoutEditor : EditorWindow
    {
        private NoteChart chart;
        private int selected;
        private Vector2 scroll;
        private string message="";
        private int songIndex;
        private static readonly string[] Songs={NoteSongCatalog.Hedwig,NoteSongCatalog.Harry,NoteSongCatalog.Christmas,NoteSongCatalog.HedwigSwingTrial};
        private string PathName=>Path.Combine(Application.streamingAssetsPath,"Notes",NoteSongCatalog.ChartFile(Songs[songIndex]));
        [MenuItem("Tools/Rhythm Wand/Note Layout Editor")]
        public static void Open() {var window=GetWindow<NoteLayoutEditor>("Note 时间与位置");window.minSize=new Vector2(580,660);window.Load();}
        private void Load()
        {try{chart=JsonUtility.FromJson<NoteChart>(File.ReadAllText(PathName));chart.Validate();selected=0;message="";}catch(Exception e){chart=null;message=e.Message;}}
        private void OnGUI()
        {
            if (songIndex >= Songs.Length) { songIndex = 0; Load(); }
            int next=EditorGUILayout.Popup("曲目",songIndex,Songs);
            if(next!=songIndex && (chart==null||EditorUtility.DisplayDialog("切换谱面","切换会丢弃当前未保存的编辑。","切换","取消"))) {
                if(File.Exists(Path.Combine(Application.streamingAssetsPath,"Notes",NoteSongCatalog.ChartFile(Songs[next])))) {songIndex=next;Load();}
                else message="找不到曲目的谱面文件："+NoteSongCatalog.ChartFile(Songs[next]);
            }
            if(GUILayout.Button("设为 Unity 编辑器试玩曲目")) {
                PlayerPrefs.SetString(NoteSongCatalog.EditorSongKey,Songs[songIndex]);PlayerPrefs.Save();
                message="已选择试玩曲目；进入 Play 后点击重载谱面。";
            }
            EditorGUILayout.HelpBox("选择一个 Note，点击预览区设置位置。时间单位为秒，位置相对于单名玩家画面。保存后在游戏按 R 重新载入。",MessageType.Info);
            if(chart==null) {if(GUILayout.Button("打开练习谱面"))Load();EditorGUILayout.LabelField(message);return;}
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button("重新读取"))Load();
            if(GUILayout.Button("保存谱面"))
                try{chart.Validate();File.WriteAllText(PathName,JsonUtility.ToJson(chart,true)+"\n");AssetDatabase.Refresh();message="已保存（运行中的游戏按 R 载入）";}catch(Exception e){message=e.Message;}
            if(GUILayout.Button("新增 Note"))
            {
                // Preview the next target while the preceding one is still approaching.
                float hit=1.5f;
                foreach(var existing in chart.notes) hit=Mathf.Max(hit,existing.hitTime+.6f);
                var list=new List<NoteDefinition>(chart.notes) {new NoteDefinition{id="n-"+Guid.NewGuid().ToString("N").Substring(0,6),appearTime=hit-1.2f,hitTime=hit}};
                chart.notes=list.ToArray();selected=chart.notes.Length-1;
            }
            EditorGUILayout.EndHorizontal();
            chart.title=EditorGUILayout.TextField("谱面名称",chart.title);
            chart.musicResource=EditorGUILayout.TextField("本地音乐（Resources 路径）",chart.musicResource);
            chart.style.radiusScale=EditorGUILayout.FloatField(new GUIContent("全谱光圈大小倍率","作用于所有音符的半径，范围 0～2，0 等同于 1。"),chart.style.radiusScale);
            if(chart.boss==null)chart.boss=new NoteBossRules();
            chart.boss.damagedScoreRatio=EditorGUILayout.Slider("Boss 战损得分比例（0 关闭）",chart.boss.damagedScoreRatio,0,1);
            chart.rules.normalPerfectSeconds=EditorGUILayout.FloatField("共用 Perfect 上限（秒）",chart.rules.normalPerfectSeconds);
            chart.rules.normalGreatSeconds=EditorGUILayout.FloatField("共用 Great 上限（秒）",chart.rules.normalGreatSeconds);
            chart.rules.normalHitFromAppearance=EditorGUILayout.Toggle("两种音符均从出现起接受命中",chart.rules.normalHitFromAppearance);
            chart.rules.normalWindowSeconds=EditorGUILayout.FloatField(chart.rules.normalHitFromAppearance ?
                "共用迟到 Good 上限（秒）" : "共用 Good 上限（秒）",chart.rules.normalWindowSeconds);
            if (!chart.rules.normalHitFromAppearance)
            {
                chart.rules.orderedHits=EditorGUILayout.Toggle("重叠轨迹按顺序判定",chart.rules.orderedHits);
                chart.rules.earlyHitLimitSeconds=EditorGUILayout.FloatField("共用提前上限（0 为不另限制）",chart.rules.earlyHitLimitSeconds);
            }
            string[] names=Array.ConvertAll(chart.notes,n=>n.id+"   "+n.appearTime.ToString("0.0")+" → "+n.hitTime.ToString("0.0")+" s");
            selected=Mathf.Clamp(EditorGUILayout.Popup("选择 Note",selected,names),0,chart.notes.Length-1);
            var note=chart.notes[selected];
            note.id=EditorGUILayout.TextField("唯一编号",note.id);
            note.appearTime=EditorGUILayout.FloatField("出现时间（秒）",note.appearTime);
            note.hitTime=EditorGUILayout.FloatField("重合 / 命中时间（秒）",note.hitTime);
            EditorGUILayout.LabelField("缩圈时长",(note.hitTime-note.appearTime).ToString("0.00")+" 秒（默认 1.2 秒）");
            note.x=EditorGUILayout.Slider("横坐标 x（左 → 右）",note.x,0,1);
            note.y=EditorGUILayout.Slider("纵坐标 y（下 → 上）",note.y,0,1);
            note.radius=EditorGUILayout.Slider("基础半径 / 画面短边",note.radius,.02f,.25f);
            note.kind=(NoteKind)EditorGUILayout.EnumPopup("类型",note.kind);
            note.phraseId=EditorGUILayout.TextField("动作分组",note.phraseId);
            if(note.kind==NoteKind.Cast) note.action=NoteAction.PhaseDefault;
            else note.action=(NoteAction)EditorGUILayout.EnumPopup("用途（跟随分段 / 轨迹 / 攻击 / 防御）",note.action);
            var effect=(RhythmWand.GameplayVFX.SpellVfxId)EditorGUILayout.EnumPopup("施法特效",note.SpellEffect);
            if(effect!=note.SpellEffect) note.spell=effect.ToString();
            bool authored=!string.IsNullOrEmpty(note.beamTier);
            bool useTier=EditorGUILayout.Toggle("按动作难度指定光束档位",authored);
            if(!useTier) note.beamTier=null;
            else {
                var tier=note.AuthoredBeamTier??RhythmWand.GameplayVFX.BurstDamageTier.DarkPurple;
                note.beamTier=((RhythmWand.GameplayVFX.BurstDamageTier)EditorGUILayout.EnumPopup("Perfect 光束档位",tier)).ToString();
            }
            if(note.kind==NoteKind.Cast) EditorGUILayout.HelpBox("杖尖在圈内时点击手机「释放」，按点击时刻使用与普通圈相同的提前和迟到档位。",MessageType.Info);
            else if(note.action==NoteAction.Trace) EditorGUILayout.HelpBox("仅引导轨迹与计分，不发射魔法。",MessageType.Info);
            else if(note.action==NoteAction.Defense) EditorGUILayout.HelpBox("生成来自 Boss 的光弹；命中后抵御并碎解光弹，不攻击 Boss。",MessageType.Info);
            else if(note.action==NoteAction.Attack) EditorGUILayout.HelpBox("命中后立即播放上方选择的施法特效，无需手机点按。",MessageType.Info);
            chart.style.targetColor=EditorGUILayout.ColorField("内圈颜色",chart.style.targetColor);
            chart.style.approachColor=EditorGUILayout.ColorField("外圈颜色",chart.style.approachColor);
            chart.style.approachScale=EditorGUILayout.Slider("外圈起始倍数",chart.style.approachScale,1.1f,5f);
            chart.style.hitColor=EditorGUILayout.ColorField("命中光效",chart.style.hitColor);
            chart.style.showRunes=EditorGUILayout.Toggle("显示符文装饰",chart.style.showRunes);
            scroll=EditorGUILayout.BeginScrollView(scroll);
            Rect area=GUILayoutUtility.GetRect(400,360,GUILayout.ExpandWidth(true));
            float width=Mathf.Min(area.width,320);Rect board=new Rect(area.center.x-width*.5f,area.y,width,width*900/800);
            EditorGUI.DrawRect(board,new Color(.035f,.025f,.075f));
            var layout = chart.style.Layout;
            Handles.BeginGUI();
            for(int i=0;i<chart.notes.Length;i++)
            {
                var n=chart.notes[i];
                Vector2 position=layout.Center(n);
                Vector2 center=new Vector2(board.x+position.x*board.width,board.y+(1-position.y)*board.height);
                float radius=n.radius*layout.RadiusScale*width;
                Handles.color=i==selected?chart.style.targetColor:new Color(.5f,.5f,.6f,.3f);
                Handles.DrawWireDisc(center,Vector3.forward,radius);
                if(i==selected) {Handles.color=chart.style.approachColor;Handles.DrawWireDisc(center,Vector3.forward,radius*chart.style.approachScale);}
                GUI.Label(new Rect(center.x-12,center.y-10,55,20),(i+1).ToString("00"));
            }
            Handles.EndGUI();
            var pointerEvent=Event.current;
            if(pointerEvent.type==EventType.MouseDown&&pointerEvent.button==0&&board.Contains(pointerEvent.mousePosition))
            {
                float x=(pointerEvent.mousePosition.x-board.x)/board.width;
                float y=1-(pointerEvent.mousePosition.y-board.y)/board.height;
                note.x=Mathf.Clamp01(.5f+(x-.5f)/layout.PositionSpread);
                note.y=Mathf.Clamp01(.5f+(y-.5f)/layout.PositionSpread);
                pointerEvent.Use();Repaint();
            }
            EditorGUILayout.EndScrollView();
            if(!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message,MessageType.Info);
        }
    }
}
