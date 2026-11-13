using RhythmWand.GameplayVFX;
using UnityEngine;

namespace PveEnvironment.CombatVFX
{
    /// <summary>Optional preview UI. Disable this component in formal gameplay.</summary>
    public sealed class PveCombatVfxDemoPanel : MonoBehaviour
    {
        [SerializeField] private PveCombatVfxBridge bridge;
        [SerializeField] private int previewPlayerId = 1;
        [SerializeField] private bool showPreviewControls = true;

        private SpellVfxHandle shieldHandle;

        private void OnGUI()
        {
            if (!showPreviewControls || bridge == null) return;
            GUILayout.BeginArea(new Rect(18f, 18f, 260f, 390f), GUI.skin.box);
            GUILayout.Label($"PVE Spell VFX · Player {previewPlayerId}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Player 1")) previewPlayerId = 1;
            if (GUILayout.Button("Player 2")) previewPlayerId = 2;
            GUILayout.EndHorizontal();
            GUILayout.Label("Burst damage → Boss");
            if (GUILayout.Button("Dark Purple")) bridge.PlayBurst(BurstDamageTier.DarkPurple, previewPlayerId);
            if (GUILayout.Button("Magenta")) bridge.PlayBurst(BurstDamageTier.Magenta, previewPlayerId);
            if (GUILayout.Button("Bright Yellow")) bridge.PlayBurst(BurstDamageTier.BrightYellow, previewPlayerId);
            if (GUILayout.Button("White")) bridge.PlayBurst(BurstDamageTier.White, previewPlayerId);
            if (GUILayout.Button("Fire → Boss")) bridge.Play(SpellVfxId.FireZone, previewPlayerId);
            if (GUILayout.Button("Protego → Self")) shieldHandle = bridge.Play(SpellVfxId.Protego, previewPlayerId);
            if (GUILayout.Button("Heal → Self / Screen")) bridge.Play(SpellVfxId.Heal, previewPlayerId);
            if (GUILayout.Button("Shield Hit"))
            {
                // Preview-only fallback: keep the production hit API handle-based,
                // but make the demo button useful after the short shield expires.
                if (!bridge.PlayShieldHit(shieldHandle, previewPlayerId))
                {
                    shieldHandle = bridge.Play(SpellVfxId.Protego, previewPlayerId);
                    bridge.PlayShieldHit(shieldHandle, previewPlayerId);
                }
            }
            if (GUILayout.Button("Stop All")) bridge.StopAll();
            GUILayout.Space(4f);
            GUILayout.Label("This panel is preview-only.");
            GUILayout.EndArea();
        }
    }
}
