using System;

namespace MusicGame.MotionDemo.Notes
{
    public static class NoteSongCatalog
    {
        public const string Hedwig = "Hedwig's Theme";
        public const string Harry = "Harry's Wondrous World";
        public const string Christmas = "Christmas at Hogwarts";
        public const string EditorSongKey = "RhythmWand.Editor.PreviewSong";
        // AI辅助：协助移植队友的三首正式谱面，按曲目标识匹配各自的谱面文件。
        public static string ChartFile(string songId) => songId switch {
            null or "" or Hedwig => "practice-notes.json",
            Harry => "harry-wondrous-world-advanced-draft.json",
            Christmas => "christmas-at-hogwarts-medium-draft.json",
            _ => throw new ArgumentException("尚未接入此曲目的可玩谱面：" + songId)
        };
        // AI辅助：协助接入分段施法：按键音符自身命中即可施法；采用阶段默认动作的普通音符在高潮段施法。
        public static bool EmitsSpell(NoteDefinition note, bool inClimax) =>
            note != null && (note.kind == NoteKind.Cast || note.action == NoteAction.Attack ||
                (note.action == NoteAction.PhaseDefault && inClimax));
    }
}
