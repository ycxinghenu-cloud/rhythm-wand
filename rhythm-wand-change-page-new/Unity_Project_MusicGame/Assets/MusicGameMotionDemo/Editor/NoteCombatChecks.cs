#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using MusicGame.MotionDemo.Notes;
using RhythmWand.GameplayVFX;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class NoteCombatChecks
    {
        private static int checks;
        private static readonly Vector2 Size = new Vector2(800,900);
        private static void Require(bool value,string message)
        {checks++;if(!value)throw new Exception("NOTE COMBAT CHECK FAILED: "+message);}
        private static NoteDefinition Note(string id,float time,NoteAction action=NoteAction.PhaseDefault,
            NoteKind kind=NoteKind.Normal,string spell=null,float x=.5f) =>
            new NoteDefinition {id=id,appearTime=time-1.2f,hitTime=time,x=x,action=action,kind=kind,spell=spell};
        private static NoteChart Chart(bool climax,params NoteDefinition[] notes) => new NoteChart {
            notes=notes,
            rules=new NoteRules {castPerfectSeconds=.3f,castGreatSeconds=.6f,castWindowSeconds=1},
            spellSections=new[] {new SpellSection{startTime=0,phase=climax?"climax":"calm"}}
        };

        // No scene, clock or native input dependencies; also executable by the local .NET harness.
        public static int Run()
        {
            checks=0;
            Require((int)NoteAction.PhaseDefault==0,"omitted action retains legacy phase behaviour");
            foreach(bool climax in new[]{false,true})
            foreach(NoteAction action in Enum.GetValues(typeof(NoteAction)))
            foreach(SpellVfxId effect in Enum.GetValues(typeof(SpellVfxId)))
            {
                var note=Note("hit",3,action,spell:effect.ToString());
                var chart=Chart(climax,note);
                var timeline=new NoteTimeline();timeline.LoadChart(chart,"P1");
                var spells=new List<SpellVfxId>();int judged=0;
                timeline.SpellCast+=(_,spell)=>spells.Add(spell);timeline.Judged+=_=>judged++;
                timeline.Advance(2.99,new NoteInput(note.Position,true),Size);
                timeline.Advance(3,new NoteInput(note.Position,true),Size);
                timeline.Advance(3.01,new NoteInput(note.Position,true,true),Size);
                bool shouldCast=action==NoteAction.Attack || (action==NoteAction.PhaseDefault && climax);
                Require(spells.Count==(shouldCast?1:0),$"phase={climax}, action={action}, effect={effect}: trigger count");
                if(shouldCast)Require(spells[0]==effect,"explicit spell survives routing, including shield/heal");
                Require(judged==1 && timeline.JudgedCount==1,"silent trace/defense still judge and score exactly once");
            }
            foreach(SpellVfxId effect in Enum.GetValues(typeof(SpellVfxId)))
            {
                var cast=Note("cast",3,kind:NoteKind.Cast,spell:effect.ToString());
                var t=new NoteTimeline();t.LoadChart(Chart(false,cast),"P1");
                int count=0;t.SpellCast+=(_,spell)=>{Require(spell==effect,"Cast uses chosen spell rather than hard-coded fire");count++;};
                t.Advance(2.99,new NoteInput(cast.Position,true),Size);
                t.Advance(3,new NoteInput(cast.Position,true),Size);
                Require(count==0,"Cast requires phone/button press");
                t.Advance(3.01,new NoteInput(cast.Position,true,true),Size);
                t.Advance(3.02,new NoteInput(cast.Position,true,true),Size);
                Require(count==1,"one successful Cast emits once");
            }
            CheckCalmCastAfterMiss();
            CheckSnapshot();
            CheckMissAndPlayers();
            foreach(string invalid in new[]{"Unknown","protego","2"," ","FireZone,Heal"})
            {
                bool rejected=false;
                try{Chart(false,Note("bad",3,spell:invalid)).Validate();}catch(ArgumentException){rejected=true;}
                Require(rejected,"reject invalid spell: "+invalid);
            }
            Require(Note("default",3).SpellEffect==SpellVfxId.RuneBeam,"omitted spell defaults to RuneBeam");
            Require(new NoteDefinition().action==NoteAction.PhaseDefault,"new notes preserve phase rules by default");
            Require(NoteSongCatalog.ChartFile(null)=="practice-notes.json","unspecified song retains current chart");
            bool badSong=false;
            try{NoteSongCatalog.ChartFile("../../escape");}catch(ArgumentException){badSong=true;}
            Require(badSong,"song IDs cannot escape the Notes directory");
            foreach(var action in new[]{(NoteAction)(-1),(NoteAction)4})
            {
                bool rejected=false;
                try{Chart(false,Note("invalid",3,action)).Validate();}catch(ArgumentException){rejected=true;}
                Require(rejected,"unknown note action is rejected");
            }
            foreach(var action in new[]{NoteAction.Attack,NoteAction.Defense})
            {
                bool rejected=false;
                try{Chart(false,Note("invalid-cast",3,action,NoteKind.Cast)).Validate();}catch(ArgumentException){rejected=true;}
                Require(rejected,"Cast cannot also be an immediate attack or defense");
            }
            return checks;
        }
        private static void CheckCalmCastAfterMiss()
        {
            var normal = Note("normal", 3, x: .2f);
            var cast = Note("cast", 5, kind: NoteKind.Cast, spell: "Protego", x: .8f);
            normal.phraseId = cast.phraseId = "phrase";
            var chart = Chart(false, normal, cast);
            chart.rules.orderedHits = true;
            foreach (bool press in new[] { true, false })
            {
                var timeline = new NoteTimeline();
                timeline.LoadChart(chart, "P1");
                var spells = new List<SpellVfxId>();
                int hats = 0;
                timeline.SpellCast += (_, spell) => spells.Add(spell);
                timeline.HitWithoutSpell += _ => hats++;
                timeline.Advance(3, new NoteInput(cast.Position, true), Size);
                timeline.Advance(4.1, new NoteInput(cast.Position, true), Size);
                Require(timeline.Entries[0].Grade == NoteGrade.Miss, "earlier ordinary note has already missed");
                timeline.Advance(5, new NoteInput(cast.Position, true, press), Size);
                if (press)
                    Require(timeline.Entries[1].Grade == NoteGrade.Perfect && spells.Count == 1 &&
                        spells[0] == SpellVfxId.Protego, "Cast immediately emits its authored spell after an earlier Miss");
                timeline.Advance(6.1, new NoteInput(cast.Position, true), Size);
                Require(hats == 0 && spells.Count == (press ? 1 : 0), "no hi-hat or repeated spell after a missed ordinary note");
                if (!press)
                    Require(timeline.Entries[1].Grade == NoteGrade.Miss, "holding inside without pressing misses the Cast");
            }
        }
        private static void CheckSnapshot()
        {
            var attack=Note("attack",3,NoteAction.Attack,spell:"Heal");
            var mutable=Chart(false,attack);
            var timeline=new NoteTimeline();timeline.LoadChart(mutable,"P1");
            mutable.rules.normalWindowSeconds=.001f;mutable.spellSections[0].phase="climax";attack.spell="FireZone";
            int count=0;timeline.SpellCast+=(_,spell)=>{Require(spell==SpellVfxId.Heal,"note snapshot retains original spell");count++;};
            timeline.Advance(3.1,new NoteInput(new Vector2(.05f,attack.y),true),Size);
            timeline.BreakInputHistory();
            timeline.Advance(3.11,new NoteInput(new Vector2(.95f,attack.y),true),Size);
            Require(count==0,"pause/calibration cannot fabricate a sweep");
            timeline.Advance(3.12,new NoteInput(attack.Position,true),Size);
            Require(count==1,"normal input resumes using loaded timing windows");
            var legacy=Note("legacy",3);var source=Chart(false,legacy);
            timeline.LoadChart(source,"P1");source.spellSections[0].phase="climax";
            int emissions=0;timeline.SpellCast+=(_,__)=>emissions++;
            timeline.Advance(2.99,new NoteInput(legacy.Position,true),Size);
            timeline.Advance(3,new NoteInput(legacy.Position,true),Size);
            Require(emissions==0,"changing source phases cannot alter loaded round");
        }
        private static void CheckMissAndPlayers()
        {
            var note=Note("attack",3,NoteAction.Attack);
            var chart=Chart(true,note);
            var p1=new NoteTimeline();var p2=new NoteTimeline();
            p1.LoadChart(chart,"P1");p2.LoadChart(chart,"P2");int one=0,two=0;
            p1.SpellCast+=(result,_)=>{Require(result.PlayerId=="P1","spell belongs to original player");one++;};
            p2.SpellCast+=(_,__)=>two++;
            p1.Advance(2.99,new NoteInput(note.Position,true),Size);
            p1.Advance(3,new NoteInput(note.Position,true),Size);
            p2.Advance(3,new NoteInput(note.Position,false),Size);
            Require(one==1 && two==0 && p2.JudgedCount==0,"P1 cannot judge or cast for disconnected P2");
            p2.Advance(4.1,new NoteInput(new Vector2(-1,-1),true),Size);
            Require(two==0 && p2.Entries[0].Grade==NoteGrade.Miss,"Miss never emits an attack");
            p1.LoadChart(chart,"P1");p1.Advance(2.99,new NoteInput(note.Position,true),Size);
            p1.Advance(3,new NoteInput(note.Position,true),Size);
            Require(one==2,"restart resets spell state for a fresh round");
        }
        [MenuItem("MusicGame/Checks/Note Combat and Spell Interface")]
        public static void RunInEditor()
        {
            int total=Run();
            // Native JsonUtility is checked in Unity, separately from the .NET-only checks.
            var old=JsonUtility.FromJson<NoteChart>("{\"notes\":[{\"id\":\"old\",\"appearTime\":1,\"hitTime\":3,\"radius\":0.026,\"x\":0.5,\"y\":0.5}]}");
            Require(old.notes[0].action==NoteAction.PhaseDefault,"missing JSON action must retain legacy phases");
            var configured=Note("shield",3,NoteAction.Defense,spell:"Protego");
            var copy=JsonUtility.FromJson<NoteDefinition>(JsonUtility.ToJson(configured));
            Require(copy.action==NoteAction.Defense && copy.SpellEffect==SpellVfxId.Protego,"JSON roundtrip preserves action and spell");
            Debug.Log("NOTE COMBAT CHECKS PASS: "+(total+2)+" assertions");
        }
    }
}
#endif
