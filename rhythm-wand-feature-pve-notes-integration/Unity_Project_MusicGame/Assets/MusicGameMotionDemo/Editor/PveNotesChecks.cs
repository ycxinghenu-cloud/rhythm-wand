#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using MusicGame.MotionDemo.Notes;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class PveNotesChecks
    {
        private static void Require(bool ok,string message) {if(!ok)throw new Exception("INTEGRATION CHECK FAILED: "+message);}
        public static void Run()
        {
            var chart=JsonUtility.FromJson<NoteChart>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath,"Notes/practice-notes.json")));
            chart.Validate();int casts=0;foreach(var note in chart.notes)if(note.kind==NoteKind.Cast)casts++;
            Require(chart.notes.Length==351&&casts==23,"351 authored notes including 23 Cast notes");
            var r=chart.rules;
            Require(r.normalPerfectSeconds==r.castPerfectSeconds&&r.normalGreatSeconds==r.castGreatSeconds&&r.normalWindowSeconds==r.castWindowSeconds,"Cast and normal share timing grades");
            foreach(var offset in new[]{-.9,-.5,-.2,0,.2,.5,.9}) {
                var note=new NoteDefinition{id="cast",appearTime=2,hitTime=4,kind=NoteKind.Cast};
                var timeline=new NoteTimeline();timeline.LoadChart(new NoteChart{rules=r,notes=new[]{note}},"P1");
                var size=new Vector2(800,900);double at=4+offset;
                timeline.Advance(at-.01,new NoteInput(note.Position,true),size);
                Require(timeline.JudgedCount==0,"position alone never casts");
                timeline.Advance(at,new NoteInput(note.Position,true,true),size);
                var expected=Math.Abs(offset)<=r.normalPerfectSeconds?NoteGrade.Perfect:Math.Abs(offset)<=r.normalGreatSeconds?NoteGrade.Great:NoteGrade.Good;
                Require(timeline.Entries[0].Grade==expected,"Cast time grade at "+offset);
                timeline.Advance(at+.01,new NoteInput(note.Position,true,true),size);
                Require(timeline.JudgedCount==1,"repeat press cannot score twice");
            }
            CheckCastReceiver();
            Debug.Log("PVE NOTES CHECKS PASS: authored chart, shared Cast windows and receiver duplicate/stale/calibration/player isolation");
        }
        private static void CheckCastReceiver()
        {
            var obj=new GameObject("Isolated Cast receive check");obj.SetActive(false);
            try {
                var receiver=obj.AddComponent<UdpReceiver>();
                var apply=typeof(UdpReceiver).GetMethod("Apply",BindingFlags.NonPublic|BindingFlags.Instance);
                void Feed(int seq,long id=0,string stream="one",int calibration=0,string player="P1",int age=0) {
                    apply.Invoke(receiver,new object[]{new MotionPacket{type="browser-motion",roomId="WEB",playerId=player,streamId=stream,
                        seq=seq,sampleTime=seq/60d,calibrationId=calibration,alpha=0,beta=55,gamma=0,
                        eventId=id,serverTimestamp=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-age,castAgeMs=0}});
                }
                Feed(1,1);Require(!receiver.TryConsumeCast("P1",out _),"first packet cannot replay a click");
                Feed(2,2);Require(receiver.TryConsumeCast("P1",out var packet)&&packet.eventId==2,"fresh click reaches Unity");
                Feed(3,2);Require(!receiver.TryConsumeCast("P1",out _),"redundant cast transmission deduplicated");
                Feed(4,3,age:1000);Require(!receiver.TryConsumeCast("P1",out _),"stale click discarded");
                Feed(5,4,calibration:1);Require(!receiver.TryConsumeCast("P1",out _),"calibration packet cannot cast");
                Feed(6,5,calibration:1);Require(receiver.TryConsumeCast("P1",out _),"fresh click after calibration accepted");
                Feed(1,6,"two");Require(!receiver.TryConsumeCast("P1",out _),"new connection cannot replay a click");
                Feed(2,7,"two");Require(receiver.TryConsumeCast("P1",out _),"new connection accepts new clicks");
                Feed(1,0,player:"P2");Feed(2,8,player:"P2");
                Require(!receiver.TryConsumeCast("P1",out _)&&receiver.TryConsumeCast("P2",out _),"P2 click cannot trigger P1");
            } finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
#endif
