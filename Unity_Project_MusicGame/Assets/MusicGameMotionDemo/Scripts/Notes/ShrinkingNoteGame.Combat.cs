using System.Collections.Generic;
using PveEnvironment;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private readonly BossAttackGraphic[] bossAttacks=new BossAttackGraphic[2];
        private readonly List<BossAttackGraphic.Bolt> visibleBolts=new List<BossAttackGraphic.Bolt>();
        private void RenderBossAttacks(int player,double now)
        {
            var battle=PveBattleSession.Instance;
            visibleBolts.Clear();
            if(player<playerCount && state!=Session.Ready && state!=Session.Finished && battle && battle.CombatVfx && !battle.Loading)
            {
                var origin=battle.CombatVfx.BossAttackViewport("P"+(player+1));
                foreach(var entry in timelines[player].Entries)
                {
                    var note=entry.Note;
                    if(note.action!=NoteAction.Defense || now<note.appearTime) continue;
                    float feedback=(float)((now-entry.JudgedAt)/chart.style.feedbackSeconds);
                    if(entry.Grade!=NoteGrade.Pending && feedback>1) continue;
                    visibleBolts.Add(new BossAttackGraphic.Bolt(origin,note.Position,
                        Mathf.Clamp01((float)((now-note.appearTime)/(note.hitTime-note.appearTime))),entry.Grade,feedback));
                }
            }
            if(bossAttacks[player]==null && visibleBolts.Count>0)
            {
                var go=new GameObject("P"+(player+1)+" Boss incoming spells",typeof(RectTransform),typeof(CanvasRenderer),typeof(BossAttackGraphic));
                go.transform.SetParent(panels[player],false);go.transform.SetAsFirstSibling();
                var rect=go.GetComponent<RectTransform>();
                rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
                bossAttacks[player]=go.GetComponent<BossAttackGraphic>();
            }
            if(bossAttacks[player]) bossAttacks[player].Present(visibleBolts);
        }
    }
}
