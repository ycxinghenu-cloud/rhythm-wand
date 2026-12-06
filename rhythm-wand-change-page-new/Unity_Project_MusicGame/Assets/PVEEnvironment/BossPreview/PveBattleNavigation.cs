using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using PveEnvironment.CombatVFX;
using RhythmWand.GameplayVFX;

namespace PveEnvironment
{
    /// <summary>Prototype-only controls. Player-facing HUD lives independently in PveBattleHud.</summary>
    public sealed class PveBattleNavigation : MonoBehaviour
    {
        private readonly Button[] scenes = new Button[4];
        private static readonly string[] ChineseNames = { "霍格沃茨大厅", "禁林", "密室", "决战石桥" };
        private static readonly string[] EnglishNames = { "Great Hall", "Forbidden Forest", "Chamber", "Battle Bridge" };
        private PveBattleUi ui;
        private PveBattleHud hud;
        private GameObject panel, debugToggle;
        private Text status, feedback, formStatus, modeLabel, toggleLabel;
        private Button normal, damaged, mode, normalAttack, fireAttack;
        private InputField scoreInput, comboInput;
        private Button playerOneButton, playerTwoButton;
        private Text scoreCaption, comboCaption;
        public string DebugPlayerId { get; private set; } = "P1";
        private PveViewModeController view;
        private PveBossFormController form;
        private PveBossHitFeedback hit;
        private PveBattleVfxController combat;
        private readonly System.Collections.Generic.List<Button> vfxButtons = new();
        private Text vfxCaption;
        private float refreshAt;
        public bool DebugPanelOpen => panel != null && panel.activeSelf;
        public bool DebugControlsEnabled { get; private set; } = true;

        private void Awake()
        {
            ui = new PveBattleUi(plain: true);
            var canvasObject = new GameObject("BattleNavigation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1100;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            hud = gameObject.AddComponent<PveBattleHud>();
            hud.Initialize(canvasObject.transform, new PveBattleUi(), PveBattleSession.Instance.PlayerOneStats, PveBattleSession.Instance.PlayerTwoStats);
            var toggle = ui.Button(canvasObject.transform, "DebugToggle", ui.Local("调试面板  +", "DEBUG  +"), 32, -76, 180);
            var toggleRect = (RectTransform)toggle.transform; toggleRect.anchorMin = toggleRect.anchorMax = Vector2.zero;
            debugToggle = toggle.gameObject; toggleLabel = toggle.GetComponentInChildren<Text>();
            toggle.onClick.AddListener(() => SetDebugPanelOpen(!DebugPanelOpen));
            var root = PveBattleUi.Panel(canvasObject.transform, "DebugPanel", 32, -910, 600, 820, true);
            root.anchorMin = root.anchorMax = Vector2.zero; panel = root.gameObject;
            ui.Text(root, "Title", "DEBUG", 24, 16, 490, 32, 20);
            ui.Button(root, "CloseDebug", "×", 532, 15, 44, 36).onClick.AddListener(() => SetDebugPanelOpen(false));
            status = ui.Text(root, "BattleStatus", "", 24, 52, 552, 26, 16, PveBattleUi.Muted);
            ui.Text(root, "SceneCaption", ui.Local("场景预览", "SCENE PREVIEW"), 24, 88, 552, 24, 16, PveBattleUi.Gold);
            for (var i = 0; i < scenes.Length; i++)
            {
                var id = PveBattleSession.SceneIds[i];
                scenes[i] = ui.Button(root, "Scene_" + id, ui.Chinese ? ChineseNames[i] : EnglishNames[i], 24 + i % 2 * 282, 118 + i / 2 * 50, 270);
                scenes[i].onClick.AddListener(() => PveBattleSession.Instance.SwitchScene(id));
            }
            mode = ui.Button(root, "ViewModeButton", "", 24, 222, 270);
            modeLabel = mode.GetComponentInChildren<Text>();
            mode.onClick.AddListener(() => { if (view != null) view.ToggleMode(); Refresh(); });
            ui.Button(root, "ReturnToMenu", ui.Local("返回主界面", "MAIN MENU"), 306, 222, 270)
                .onClick.AddListener(() => PveBattleSession.Instance.ReturnToMenu());
            normal = ui.Button(root, "NormalButton", ui.Local("正常形态", "NORMAL"), 24, 276, 132);
            damaged = ui.Button(root, "DamagedButton", ui.Local("战损形态", "DAMAGED"), 166, 276, 132);
            normalAttack = ui.Button(root, "NormalAttackButton", ui.Local("普通攻击", "ATTACK"), 308, 276, 126);
            fireAttack = ui.Button(root, "FireAttackButton", ui.Local("火焰连击", "FIRE HITS"), 444, 276, 132);
            normal.onClick.AddListener(() => { if (form != null) form.SetNormalForm(); Refresh(); });
            damaged.onClick.AddListener(() => { if (form != null) form.SetDamagedForm(); Refresh(); });
            normalAttack.onClick.AddListener(() => { if (hit != null) hit.PlayNormalAttack(); });
            fireAttack.onClick.AddListener(() => { if (hit != null) hit.PlayFireAttack(); });
            formStatus = ui.Text(root, "FormStatus", "", 24, 324, 552, 26, 15, PveBattleUi.Muted);
            playerOneButton = ui.Button(root, "DebugPlayerP1", "PLAYER 1", 24, 358, 132, 36);
            playerTwoButton = ui.Button(root, "DebugPlayerP2", "PLAYER 2", 166, 358, 132, 36);
            playerOneButton.onClick.AddListener(() => SelectDebugPlayer("P1"));
            playerTwoButton.onClick.AddListener(() => SelectDebugPlayer("P2"));
            ui.Button(root, "ResetAllStats", "RESET BOTH PLAYERS", 306, 358, 270, 36).onClick.AddListener(() =>
            {
                PveBattleSession.Instance.ResetRound(); SyncInputs(); feedback.text = "P1 + P2 values reset";
            });
            scoreCaption = ui.Text(root, "ScoreCaption", "P1 SCORE", 24, 409, 260, 26, 17, PveBattleUi.Gold);
            comboCaption = ui.Text(root, "ComboCaption", "P1 COMBO", 306, 409, 270, 26, 17, PveBattleUi.Gold);
            scoreInput = ui.Input(root, "ScoreInput", 24, 442, 270, 32);
            scoreInput.contentType = InputField.ContentType.DecimalNumber;
            comboInput = ui.Input(root, "ComboInput", 306, 442, 270, 10);
            ui.Button(root, "ApplyStats", ui.Local("应用数值", "APPLY VALUES"), 24, 500, 270).onClick.AddListener(ApplyDebugValues);
            ui.Button(root, "ResetStats", "RESET SELECTED PLAYER", 306, 500, 270).onClick.AddListener(() =>
            {
                PveBattleSession.Instance.GetPlayerStats(DebugPlayerId).ResetRound(); SyncInputs(); feedback.text = DebugPlayerId + " values reset";
            });
            feedback = ui.Text(root, "DebugFeedback", ui.Local("仅供测试 · 不参与音符判定或计分", "PREVIEW ONLY / No judgement or scoring"), 24, 556, 552, 42, 15, PveBattleUi.Muted);
            vfxCaption = ui.Text(root, "VfxCaption", "", 24, 606, 552, 26, 17);
            var tiers = new[] { BurstDamageTier.DarkPurple, BurstDamageTier.Magenta, BurstDamageTier.BrightYellow, BurstDamageTier.White };
            var labels = new[] { "PURPLE BOLT", "MAGENTA BOLT", "YELLOW BOLT", "WHITE BOLT" };
            for (int i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                var button = ui.Button(root, "VfxBurst_" + tier, labels[i], 24 + i * 142, 640, 126);
                button.onClick.AddListener(() => combat.Play(SpellVfxId.RuneBeam, DebugPlayerId, tier));
                vfxButtons.Add(button);
            }
            AddVfxButton(root, "VfxFire", "FIRE", 24, 690, () => combat.Play(SpellVfxId.FireZone, DebugPlayerId));
            AddVfxButton(root, "VfxShield", "SHIELD", 212, 690, () => combat.Play(SpellVfxId.Protego, DebugPlayerId));
            AddVfxButton(root, "VfxHeal", "HEAL", 400, 690, () => combat.Play(SpellVfxId.Heal, DebugPlayerId));
            AddVfxButton(root, "VfxShieldHit", "SHIELD HIT", 24, 740, () => combat.PlayShieldHit(DebugPlayerId));
            AddVfxButton(root, "VfxStopPlayer", "STOP SELECTED", 212, 740, () => combat.StopPlayer(DebugPlayerId));
            AddVfxButton(root, "VfxStopAll", "STOP ALL VFX", 400, 740, () => combat.StopAll());
            SetDebugPanelOpen(false);
        }
        private void AddVfxButton(RectTransform root, string name, string label, float x, float y, UnityEngine.Events.UnityAction action)
        {
            var button = ui.Button(root, name, label, x, y, 176);
            button.onClick.AddListener(action); vfxButtons.Add(button);
        }
        private void Update() { if (Time.unscaledTime >= refreshAt) { refreshAt = Time.unscaledTime + .1f; Refresh(); } }

        // Preserve serialized editor preview controls, but suppress their runtime canvas.
        public void BindScene()
        {
            view = FindFirstObjectByType<PveViewModeController>();
            combat = PveBattleSession.Instance.CombatVfx;
            var preview = GameObject.Find("PVE_Environment/PreviewOnly/BossFormControls");
            if (preview != null) preview.SetActive(false);
            Refresh();
        }
        public void SetDebugControlsEnabled(bool enabled)
        {
            DebugControlsEnabled = enabled;
            debugToggle.SetActive(enabled);
            if (!enabled) SetDebugPanelOpen(false);
        }
        public void SetDebugPanelOpen(bool open)
        {
            panel.SetActive(open && DebugControlsEnabled);
            toggleLabel.text = DebugPanelOpen ? ui.Local("收起调试面板  −", "DEBUG  −") : ui.Local("调试面板  +", "DEBUG  +");
            if (DebugPanelOpen) SyncInputs();
        }
        private void SyncInputs()
        {
            var stats = PveBattleSession.Instance.GetPlayerStats(DebugPlayerId);
            scoreInput.SetTextWithoutNotify(stats.Score.ToString(CultureInfo.InvariantCulture));
            comboInput.SetTextWithoutNotify(stats.Combo.ToString(CultureInfo.InvariantCulture));
            scoreCaption.text = DebugPlayerId + " SCORE";
            comboCaption.text = DebugPlayerId + " COMBO";
        }
        private void SelectDebugPlayer(string playerId)
        {
            DebugPlayerId = playerId;
            SyncInputs();
            Refresh();
        }
        private void ApplyDebugValues()
        {
            if (!decimal.TryParse(scoreInput.text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var score) ||
                !int.TryParse(comboInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out var combo))
            {
                feedback.text = ui.Local("分数需为非负数，连击需为非负整数，数值不能超出范围", "Enter a nonnegative score and integer combo within range");
                return;
            }
            PveBattleSession.Instance.GetPlayerStats(DebugPlayerId).SetValues(score, combo);
            feedback.text = DebugPlayerId + " values applied";
        }
        public void Refresh()
        {
            var session = PveBattleSession.Instance;
            if (session == null || status == null) return;
            var single = view != null && view.IsSinglePlayer;
            hud.SetLayout(single, view != null && !session.Loading);
            if (single && DebugPlayerId == "P2") { DebugPlayerId = "P1"; SyncInputs(); }
            form = combat != null ? combat.GetBossForm(DebugPlayerId) : null;
            hit = combat != null ? combat.GetBossHit(DebugPlayerId) : null;
            vfxCaption.text = DebugPlayerId + " VFX / BOLTS + FIRE: BOSS / SHIELD + HEAL: SELF";
            foreach (var button in vfxButtons) button.interactable = combat != null && !session.Loading;
            playerOneButton.interactable = DebugPlayerId != "P1";
            playerTwoButton.interactable = !single && DebugPlayerId != "P2";
            for (var i = 0; i < scenes.Length; i++) scenes[i].interactable = !session.Loading && session.CurrentSceneId != PveBattleSession.SceneIds[i];
            mode.interactable = view != null && !session.Loading;
            normal.interactable = form != null && form.IsDamaged && !session.Loading;
            damaged.interactable = form != null && !form.IsDamaged && !session.Loading;
            normalAttack.interactable = fireAttack.interactable = hit != null && !session.Loading;
            modeLabel.text = single ? ui.Local("切换为双人模式", "SWITCH TO DUO") : ui.Local("切换为单人模式", "SWITCH TO SOLO");
            status.text = session.Loading ? ui.Local("正在切换场景…", "Loading scene…") :
                ui.Local(single ? "单人模式" : "双人模式", single ? "SOLO" : "DUO") + "  ·  " +
                ui.Local("手柄 ", "Controllers ") + session.ConnectedPlayers + (single ? "/1" : "/2");
            formStatus.text = form == null ? "" : DebugPlayerId + " / " + ui.Local(form.IsDamaged ? "当前：战损形态" : "当前：正常形态", form.IsDamaged ? "DAMAGED FORM" : "NORMAL FORM") +
                (form.IsDamaged && form.UsesNormalForDamaged ? ui.Local(" · 暂用原形象", " / Placeholder") : "");
        }
    }
}
