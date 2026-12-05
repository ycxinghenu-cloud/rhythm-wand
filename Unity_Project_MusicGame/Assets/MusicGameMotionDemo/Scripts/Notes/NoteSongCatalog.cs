using System;

namespace MusicGame.MotionDemo.Notes
{
    public static class NoteSongCatalog
    {
        public const string Hedwig = "Hedwig's Theme";
        public const string Harry = "Harry's Wondrous World";
        public const string Christmas = "Christmas at Hogwarts";
        public const string HedwigSwingTrial = "Hedwig's Theme - Wide Swing Trial";
        public const string EditorSongKey = "RhythmWand.Editor.PreviewSong";
        public static string ChartFile(string songId) => songId switch {
            null or "" or Hedwig => "practice-notes.json",
            Harry => "harry-wondrous-world-advanced-draft.json",
            Christmas => "christmas-at-hogwarts-medium-draft.json",
            HedwigSwingTrial => "hedwig-wide-swing-trial.json",
            _ => throw new ArgumentException("尚未接入此曲目的可玩谱面：" + songId)
        };
        public static bool EmitsSpell(NoteDefinition note, bool inClimax) =>
            note != null && (note.kind == NoteKind.Cast || note.action == NoteAction.Attack ||
                (note.action == NoteAction.PhaseDefault && inClimax));
    }
}
