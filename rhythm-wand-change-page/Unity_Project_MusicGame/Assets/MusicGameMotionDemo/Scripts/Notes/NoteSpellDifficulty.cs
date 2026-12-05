using System;
using RhythmWand.GameplayVFX;

namespace MusicGame.MotionDemo.Notes
{
    public static class NoteSpellDifficulty
    {
        public static BurstDamageTier ResolveTier(NoteDefinition note,NoteGrade grade)
        {
            if(grade==NoteGrade.Miss || grade==NoteGrade.Pending)
                throw new ArgumentException("未命中的 Note 不应释放咒语。");
            var authored=note?.AuthoredBeamTier;
            if(!authored.HasValue) return grade==NoteGrade.Perfect?BurstDamageTier.White:
                grade==NoteGrade.Great?BurstDamageTier.BrightYellow:BurstDamageTier.Magenta;
            int penalty=grade==NoteGrade.Perfect?0:grade==NoteGrade.Great?1:2;
            return (BurstDamageTier)Math.Max(0,(int)authored.Value-penalty);
        }
    }
}
