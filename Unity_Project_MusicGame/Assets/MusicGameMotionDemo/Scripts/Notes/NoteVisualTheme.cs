using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Target, travelling ring and Cast accent in screen-space UI colours.</summary>
    public readonly struct NoteVisualTheme
    {
        public readonly Color Target;
        public readonly Color Approach;
        public readonly Color Cast;
        public readonly Color? Face;
        public readonly Color? Light;

        private NoteVisualTheme(int target, int approach, int cast, int? face = null, int? light = null)
        {
            Target = FromRgb(target);
            Approach = FromRgb(approach);
            Cast = FromRgb(cast);
            Face = face.HasValue ? (Color?)FromRgb(face.Value) : null;
            Light = light.HasValue ? (Color?)FromRgb(light.Value) : null;
        }

        private static Color32 FromRgb(int rgb) =>
            new Color32((byte)((rgb >> 16) & 255), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), 255);

        // Cool and warm voices keep the two players distinct on the same backdrop.
        private static readonly NoteVisualTheme HallBlue = new NoteVisualTheme(0x426FED, 0x4185FF, 0xFF8FE0, face: 0x173BA0, light: 0xE7F7FF);
        private static readonly NoteVisualTheme HallGold = new NoteVisualTheme(0xDF9957, 0xFFAB46, 0xFF91B8, face: 0x623D26, light: 0xFFF0D8);
        private static readonly NoteVisualTheme ForestMint = new NoteVisualTheme(0xA0FFDD, 0x21F4AE, 0xFFD2F6);
        private static readonly NoteVisualTheme ForestLantern = new NoteVisualTheme(0xFFF0AC, 0xFFD443, 0xFFADE0);
        private static readonly NoteVisualTheme ChamberIce = new NoteVisualTheme(0xB6F6FF, 0x2ADFFF, 0xF3A2E2);
        private static readonly NoteVisualTheme ChamberAmethyst = new NoteVisualTheme(0xE3CAFF, 0xBB8BFF, 0xFFA2C1);
        private static readonly NoteVisualTheme BridgeStorm = new NoteVisualTheme(0xD4D9FF, 0x819FFF, 0xFF93D5);
        private static readonly NoteVisualTheme BridgeEmber = new NoteVisualTheme(0xFFCCA0, 0xFF794B, 0xFF8CB1);

        // AI辅助：协助按四个场景和玩家席位调整配色，使用八种组合对照背景检查光圈辨识度。
        public static NoteVisualTheme ForScene(string sceneId, int playerIndex)
        {
            bool secondPlayer = playerIndex == 1;
            switch (sceneId)
            {
                case "ForbiddenForest": return secondPlayer ? ForestLantern : ForestMint;
                case "Chamber": return secondPlayer ? ChamberAmethyst : ChamberIce;
                case "BattleBridge": return secondPlayer ? BridgeEmber : BridgeStorm;
                default: return secondPlayer ? HallGold : HallBlue;
            }
        }
    }
}
