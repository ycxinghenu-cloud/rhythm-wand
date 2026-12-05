#if UNITY_EDITOR
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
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
            Require(chart.notes.Length>0&&casts>0,"authored notes include Cast phrases");
            var r=chart.rules.Copy();
            // Boundary tests exercise the legacy one-second rule independently of
            // editable charts, which can opt in to tighter linked-note timing.
            r.normalPerfectSeconds=.3f;
            r.normalGreatSeconds=.6f;
            r.normalWindowSeconds=1;
            r.orderedHits=false;r.earlyHitLimitSeconds=0;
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
            CheckSpellPhrases();
            CheckHitAudioResources();
            NoteCombatChecks.RunInEditor();
            BossScoreProgressChecks.Run();
            DenseChartChecks.Run();
            WideSwingTrialChecks.Run();
            CheckCastReceiver();
            Debug.Log("PVE NOTES CHECKS PASS: authored chart, timing, spell phases, hit sound hook, confirmed Cast replies and player isolation");
        }
        private static void CheckSpellPhrases()
        {
            NoteDefinition Note(string id, float hit, float x, NoteKind kind, string spell = null) =>
                new NoteDefinition { id = id, appearTime = hit - 1.2f, hitTime = hit, x = x, kind = kind, spell = spell };
            var normal = Note("normal", 2, .2f, NoteKind.Normal);
            var button = Note("button", 2.4f, .8f, NoteKind.Cast);
            var next = Note("next", 4, .8f, NoteKind.Cast, "FireZone");
            var chart = new NoteChart {
                notes = new[] { next, button, normal, Note("shield", 5, .8f, NoteKind.Normal, "Protego"),
                    Note("heal", 6, .8f, NoteKind.Cast, "Heal"), Note("after", 8, .8f, NoteKind.Cast) },
                spellSections = new[] { new SpellSection { startTime = 5, phase = "climax" },
                    new SpellSection { startTime = 7, phase = "calm" } }
            };
            var size = new Vector2(800, 900);
            var press = new NoteInput(button.Position, true, true);
            foreach (bool complete in new[] { true, false })
            {
                var t = new NoteTimeline();
                t.LoadChart(chart, "P1");
                var spells = new System.Collections.Generic.List<string>();
                var ordinarySounds = new System.Collections.Generic.List<string>();
                t.HitWithoutSpell += hit => ordinarySounds.Add(hit.NoteId);
                t.SpellCast += (result, spell) => spells.Add(result.NoteId + "/" + spell);
                t.Advance(2.4, press, size);
                Require(string.Join(",", spells) == "button/RuneBeam", "calm Cast fires immediately with a preceding note pending");
                Require(ordinarySounds.Count == 0, "the button plays only the spell cue");
                if (complete) t.Advance(2.5, new NoteInput(normal.Position, true), size);
                t.Advance(3.1, new NoteInput(button.Position, true), size);
                Require(string.Join(",", spells) == "button/RuneBeam", "a later judgement cannot replay or cancel the spell");
                t.Advance(4, press, size);
                t.Advance(4.85, new NoteInput(button.Position, true), size);
                t.Advance(5, new NoteInput(button.Position, true), size);
                t.Advance(6, press, size);
                t.Advance(8, press, size);
                Require(string.Join(",", ordinarySounds) == (complete ? "normal" : ""),
                    "only a successful non-casting hit plays the closed hat; Miss stays silent");
                Require(string.Join(",", spells) == "button/RuneBeam,next/FireZone,shield/Protego,heal/Heal,after/RuneBeam",
                    "each successful Cast plays one spell across phrases and section boundaries");
                t.LoadChart(chart, "P2");
                ordinarySounds.Clear();
                t.Advance(3.6, new NoteInput(button.Position,true),size);
                Require(ordinarySounds.Count == 0, "ordinary and button misses stay silent");
                Require(t.Entries[1].Grade == NoteGrade.Miss && spells[spells.Count-1]=="after/RuneBeam", "missed button never casts after reload");
            }
        }

        private static void CheckHitAudioResources()
        {
            var obj = new GameObject("Hit audio routing check");
            try
            {
                var game = obj.AddComponent<ShrinkingNoteGame>();
                const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(ShrinkingNoteGame).GetMethod("LoadHitSounds", methods).Invoke(game, null);
                var hat = (AudioClip)typeof(ShrinkingNoteGame).GetField("hatSound", methods).GetValue(game);
                var spell = (AudioClip)typeof(ShrinkingNoteGame).GetField("spellSound", methods).GetValue(game);
                Require(hat && hat.name == "808-closed-hat" && Mathf.Abs(hat.length - .25f) < .01f,
                    "all non-casting hits use the same dry closed hat");
                Require(spell && spell.name == "magic-missiles" && spell.samples == 70057 &&
                    spell.frequency == 44100 && spell.channels == 2,
                    "all confirmed spells use the selected stereo Magic Missiles tail");
                var spellSamples = new float[spell.samples * spell.channels];
                Require(spell.GetData(spellSamples, 0), "spell PCM can be read after import");
                float spellPeak = 0;
                foreach (float sample in spellSamples)
                    spellPeak = Mathf.Max(spellPeak, Mathf.Abs(sample));
                Require(spellPeak > .69f && spellPeak < .74f,
                    "the imported spell cue retains its boosted peak and headroom");
                var chart = new NoteChart {
                    musicResource = "NoteMusic/hedwig-theme",
                    notes = new[] { new NoteDefinition { id = "test", hitTime = 2f } }
                };
                game.LoadChart(chart);
                game.LoadChart(chart);
                var music = obj.GetComponentInChildren<RoundMusicGain>();
                Require(music && music.gameObject != obj && obj.GetComponentsInChildren<AudioSource>().Length == 2,
                    "chart reload reuses one music source isolated from hit sounds");
                var samples = new[] { .2f, -.2f, 1f, -1f };
                typeof(RoundMusicGain).GetMethod("OnAudioFilterRead", methods).Invoke(music, new object[] { samples, 2 });
                var musicVolume = music.GetComponent<AudioSource>().volume;
                Require(Mathf.Approximately(samples[0] * musicVolume, .55f) &&
                    Mathf.Approximately(samples[1] * musicVolume, -.55f),
                    "round music at a 0.2 input has 2.5 times its previous 0.22 output in both channels");
                var hitSource = obj.GetComponent<AudioSource>();
                Require(hitSource && !hitSource.mute && Mathf.Approximately(hitSource.volume, 1f) && hitSource.spatialBlend == 0f,
                    "note feedback plays at full source volume in both player viewports");
                Require(samples[2] > .97f && samples[2] < 1f && Mathf.Approximately(samples[2], -samples[3]),
                    "loudest music transients stay below full scale without hard clipping");
            }
            finally { UnityEngine.Object.DestroyImmediate(obj); }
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
                CheckHitReply(receiver, packet);
                Feed(3,2);Require(!receiver.TryConsumeCast("P1",out _),"redundant cast transmission deduplicated");
                Feed(4,3,age:1000);Require(!receiver.TryConsumeCast("P1",out _),"stale click discarded");
                Feed(5,4,calibration:1);Require(!receiver.TryConsumeCast("P1",out _),"calibration packet cannot cast");
                Feed(6,5,calibration:1);Require(receiver.TryConsumeCast("P1",out _),"fresh click after calibration accepted");
                Feed(1,6,"two");Require(!receiver.TryConsumeCast("P1",out _),"new connection cannot replay a click");
                Feed(2,7,"two");Require(receiver.TryConsumeCast("P1",out _),"new connection accepts new clicks");
                Feed(1,0,player:"P2");Feed(2,8,player:"P2");
                Require(!receiver.TryConsumeCast("P1",out _)&&receiver.TryConsumeCast("P2",out _),"P2 click cannot trigger P1");
                var game=obj.GetComponent<ShrinkingNoteGame>();
                var wand=obj.GetComponent<BrowserWandController>();
                var first=new NoteDefinition {id="burst-a",x=.5f,y=.5f,hitTime=2,kind=NoteKind.Cast};
                var second=new NoteDefinition {id="burst-b",x=.5f,y=.5f,hitTime=2,kind=NoteKind.Cast};
                game.LoadChart(new NoteChart {notes=new[]{first,second}},new PracticeNoteClock());
                Feed(3,9,"two");Feed(4,10,"two");Feed(5,10,"two");
                Require(wand.TryAdvanceCast() && wand.LatestCastSequence==9,"first queued phone press is preserved");
                const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
                var type=typeof(ShrinkingNoteGame);
                var sequences=(long[])type.GetField("castSequence",fields).GetValue(game);
                sequences[0]=wand.LatestCastSequence;
                ((NoteInput[])type.GetField("frameInputs",fields).GetValue(game))[0]=new NoteInput(first.Position,true,true);
                var timeline=((NoteTimeline[])type.GetField("timelines",fields).GetValue(game))[0];
                var ids=new System.Collections.Generic.List<long>();
                timeline.Judged+=j=>{if(j.Grade==NoteGrade.Perfect) ids.Add(sequences[0]);};
                type.GetMethod("AdvancePlayer",fields).Invoke(game,new object[]{0,2d,new Vector2(800,900)});
                Require(ids.Count==2 && ids[0]==9 && ids[1]==10 && !wand.TryAdvanceCast(),
                    "two real presses arriving in one frame each judge a Cast with its original ID; retransmission is ignored");
            } finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
        private static void CheckHitReply(UdpReceiver receiver, MotionPacket press)
        {
            const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
            var wand = receiver.gameObject.AddComponent<BrowserWandController>();
            var game = receiver.gameObject.AddComponent<ShrinkingNoteGame>();
            typeof(BrowserWandController).GetField("receiver", fields).SetValue(wand, receiver);
            typeof(BrowserWandController).GetField("latestCastPacket", fields).SetValue(wand, press);
            ((IMotionGestureSource[])typeof(ShrinkingNoteGame).GetField("inputs", fields).GetValue(game))[0] = wand;
            int soundRequests = 0;
            game.NoteHitSoundRequested += _ => soundRequests++;
            var judged = typeof(ShrinkingNoteGame).GetMethod("OnJudged", fields);
            var fixtureNotes=new System.Collections.Generic.List<NoteDefinition>();
            foreach (string id in new[]{"normal","miss","mouse","Perfect","Great","Good"})
                fixtureNotes.Add(new NoteDefinition {id=id,phraseId=id,appearTime=0,hitTime=1,
                    kind=id=="normal"?NoteKind.Normal:NoteKind.Cast});
            game.LoadChart(new NoteChart {notes=fixtureNotes.ToArray(),
                spellSections=new[]{new SpellSection {startTime=0,phase="climax"}}},new PracticeNoteClock());
            ((long[])typeof(ShrinkingNoteGame).GetField("castSequence", fields).GetValue(game))[0] = press.eventId;
            void Judge(string id, NoteKind kind, NoteGrade grade) => judged.Invoke(game, new object[] {
                0, new NoteJudgement("P1", new NoteDefinition { id = id, kind = kind, hitTime = 1 }, grade, 1, 0) });

            using var listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var client = typeof(UdpReceiver).GetField("client", fields);
            client.SetValue(receiver, sender);
            try
            {
                press.ackPort = ((IPEndPoint)listener.Client.LocalEndPoint).Port;
                listener.Client.ReceiveTimeout = 500;
                Judge("normal", NoteKind.Normal, NoteGrade.Perfect);
                Judge("miss", NoteKind.Cast, NoteGrade.Miss);
                var mouse = typeof(ShrinkingNoteGame).GetField("mousePreview", fields);
                mouse.SetValue(game, true);
                Judge("mouse", NoteKind.Cast, NoteGrade.Great);
                mouse.SetValue(game, false);
                Require(listener.Available == 0, "normal, miss and mouse results do not pulse a phone");
                Require(soundRequests == 2, "sound hook fires for ordinary and Cast hits only");
                foreach (var grade in new[] { NoteGrade.Perfect, NoteGrade.Great, NoteGrade.Good })
                {
                    Judge(grade.ToString(), NoteKind.Cast, grade);
                    IPEndPoint origin = null;
                    var reply = JsonUtility.FromJson<MotionPacket>(Encoding.UTF8.GetString(listener.Receive(ref origin)));
                    Require(reply.type == "cast-hit" && reply.playerId == press.playerId && reply.streamId == press.streamId
                        && reply.eventId == press.eventId, "successful Cast replies to its original press");
                    Judge(grade.ToString(), NoteKind.Cast, grade);
                    Require(listener.Available == 0, "a counted note cannot issue a second reply");
                }
                Require(soundRequests == 5, "duplicate judgements cannot request sound twice");
            }
            finally { client.SetValue(receiver, null); }
        }
    }
}
#endif
