#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace PveEnvironment.Editor
{
    public static class PveBattleNavigationValidation
    {
        private static EnterPlayModeOptions oldOptions;
        private static bool oldEnabled, finishing, returnClicked;
        private static int phase, index, exitCode;
        private static double deadline;
        private static float since;
        public static void Run()
        {
            PveBattleSdfSetup.EnsureResources();
            PveCombatVfxSetup.Prepare();
            oldOptions = EditorSettings.enterPlayModeOptions; oldEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene(PveViewModeSetup.ScenePaths[0]);
            phase = -1; index = 0; finishing = returnClicked = false; exitCode = 0; deadline = EditorApplication.timeSinceStartup + 120;
            EditorApplication.update += Tick; EditorApplication.EnterPlaymode();
        }
        private static void Tick()
        {
            try
            {
                if (finishing)
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                    EditorSettings.enterPlayModeOptions = oldOptions; EditorSettings.enterPlayModeOptionsEnabled = oldEnabled;
                    if (exitCode == 0 && returnClicked) Debug.Log("ALL_BATTLE_NAVIGATION_TESTS_PASSED: HUD API, debug inputs, invalid values, mode visibility, forms/attacks, four scenes, retained stats, return button.");
                    EditorApplication.update -= Tick; EditorApplication.Exit(exitCode); return;
                }
                Require(EditorApplication.timeSinceStartup < deadline, "Navigation timeout.");
                if (!EditorApplication.isPlaying) return;
                if (phase == -1) { since = Time.realtimeSinceStartup; phase = 0; return; }
                if (Time.realtimeSinceStartup - since < 0.4f) return;
                var session = PveBattleSession.Instance;
                Require(session != null, "Session bootstrap failed.");
                if (phase == 0)
                {
                    Require(!session.GetComponent<PveBattleNavigation>().DebugPanelOpen && session.GetComponent<PveBattleHud>().IsDualPlayerVisible, "Dual preview should show both HUDs with debug closed.");
                    Click(GameObject.Find("PVE_BattleSession/BattleNavigation/DebugToggle").GetComponent<Button>());
                    phase = 3;
                }
                else if (phase == 3)
                {
                    ValidateHud(session);
                    var input = GameObject.Find(PanelPath + "ScoreInput").GetComponent<InputField>();
                    input.text = "";
                    EventSystem.current.SetSelectedGameObject(input.gameObject);
                    input.ActivateInputField();
                    phase = 4;
                }
                else if (phase == 4)
                {
                    var input = GameObject.Find(PanelPath + "ScoreInput").GetComponent<InputField>();
                    Require(input.isFocused, "Numeric field could not acquire keyboard focus.");
                    foreach (var digit in "8750") input.ProcessEvent(new Event { type = EventType.KeyDown, character = digit });
                    Require(input.text == "8750", "Numeric field keyboard editing failed.");
                    input.DeactivateInputField();
                    EventSystem.current.SetSelectedGameObject(null);
                    Click(Control("ApplyStats"));
                    Require(session.Stats.Score == 8750, "Typed score not applied.");
                    session.Stats.SetValues(123456, 42);
                    Click(Control("ViewModeButton"));
                    Debug.Log("BATTLE_HUD_KEYBOARD_PASS: focus, character events, apply.");
                    phase = 1;
                }
                else if (phase == 1)
                {
                    var view = UnityEngine.Object.FindFirstObjectByType<PveViewModeController>();
                    Require(!view.IsSinglePlayer && session.Mode == "dual", "Dual mode was not preserved.");
                    Require(UnityEngine.Object.FindObjectsByType<PveBattleSession>(FindObjectsSortMode.None).Length == 1, "Duplicate session.");
                    Require(session.Stats.Score == 123456 && session.Stats.Combo == 42, "Preview scene switch lost HUD state.");
                    Require(session.GetComponent<PveBattleHud>().IsDualPlayerVisible, "Dual-player HUD hidden.");
                    Require(session.PlayerTwoStats.Score == 654321 && session.PlayerTwoStats.Combo == 21, "P2 values lost during scene switch.");
                    var preview = view.transform.Find("BossFormControls");
                    Require(preview != null && !preview.gameObject.activeSelf, "Legacy test controls still visible.");
                    Click(Control("DamagedButton"));
                    Require(session.CombatVfx.GetBossForm("P1").IsDamaged, "Form button not wired.");
                    Click(Control("NormalButton"));
                    Click(Control("NormalAttackButton"));
                    Require(session.CombatVfx.GetBossHit("P1").IsFlashing, "Normal attack button not wired.");
                    Click(Control("FireAttackButton"));
                    Require(session.CombatVfx.GetBossHit("P1").IsBurning, "Fire button not wired.");
                    Require(session.Stats.Score == 123456 && session.Stats.Combo == 42, "Preview attacks changed score.");
                    Require(session.PlayerTwoStats.Score == 654321 && session.PlayerTwoStats.Combo == 21, "Preview attacks changed P2 values.");
                    index++;
                    if (index == 5)
                    {
                        finishing = true;
                        returnClicked = true;
                        Click(Control("ReturnToMenu"));
                        return;
                    }
                    var id = PveBattleSession.SceneIds[index % 4];
                    Click(Control("Scene_" + id));
                    Require(session.Loading, "Scene button did not start loading.");
                    phase = 2;
                }
                else if (!session.Loading)
                {
                    Require(session.CurrentSceneId == PveBattleSession.SceneIds[index % 4], "Wrong destination scene.");
                    Debug.Log("BATTLE_NAVIGATION_PASS: " + session.CurrentSceneId);
                    phase = 1;
                }
                since = Time.realtimeSinceStartup;
            }
            catch (Exception error)
            {
                Debug.LogException(error); exitCode = 1; finishing = true;
                if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            }
        }
        private const string PanelPath = "PVE_BattleSession/BattleNavigation/DebugPanel/";
        private static Button Control(string name) => GameObject.Find(PanelPath + name).GetComponent<Button>();
        private static void ValidateHud(PveBattleSession session)
        {
            var nav = session.GetComponent<PveBattleNavigation>();
            var hud = session.GetComponent<PveBattleHud>();
            var stats = session.Stats;
            Require(nav.DebugPanelOpen, "Debug panel did not open.");
            Click(Control("ViewModeButton"));
            Require(hud.IsVisible, "HUD missing in solo mode.");
            stats.SetValues(-1, -4);
            Require(stats.Score == 0 && stats.Combo == 0, "Negative public API values not clamped.");
            stats.SetScore(long.MaxValue); stats.SetCombo(int.MaxValue);
            Require(hud.DisplayedScore == "9223372036854775807.00" && hud.DisplayedCombo == "2147483647", "Large HUD values lost digits.");
            ValidateSdfGeometry(session);
            Click(Control("ResetStats"));
            Require(hud.DisplayedScore == "0.00" && hud.DisplayedCombo == "0", "Reset failed.");
            stats.SetScore(28.875m);
            Require(stats.Score == 28.875m && hud.DisplayedScore == "28.88", "HUD must round only its display, not the stored score.");
            var score = GameObject.Find(PanelPath + "ScoreInput").GetComponent<InputField>();
            var combo = GameObject.Find(PanelPath + "ComboInput").GetComponent<InputField>();
            score.text = "28.875"; combo.text = "1"; Click(Control("ApplyStats"));
            Require(stats.Score == 28.875m && hud.DisplayedScore == "28.88", "Debug input preserves decimal precision.");
            score.text = "123456"; combo.text = "42"; Click(Control("ApplyStats"));
            Require(hud.DisplayedScore == "123456.00" && hud.DisplayedCombo == "42", "Debug apply failed.");
            score.text = "999999999999999999999999999999"; Click(Control("ApplyStats"));
            Require(stats.Score == 123456 && stats.Combo == 42, "Overflow altered values.");
            score.text = ""; Click(Control("ApplyStats"));
            Require(stats.Score == 123456, "Empty input altered score.");
            score.text = "123"; combo.text = "2147483648"; Click(Control("ApplyStats"));
            Require(stats.Score == 123456 && stats.Combo == 42, "Invalid combo partially applied score.");
            score.text = "-1"; combo.text = "42"; Click(Control("ApplyStats"));
            Require(stats.Score == 123456, "Negative debug value accepted.");
            Click(Control("ViewModeButton")); Require(hud.IsDualPlayerVisible && !hud.IsSinglePlayerVisible, "Dual HUD missing.");
            ValidateDualPlayers(session, score, combo);
            Click(Control("ViewModeButton")); Require(hud.IsSinglePlayerVisible && !hud.IsDualPlayerVisible, "HUD did not return in solo mode.");
            Require(nav.DebugPlayerId == "P1" && !Control("DebugPlayerP2").interactable, "Solo mode must target P1 in debug.");
            Require(session.PlayerTwoStats.Score == 654321 && session.PlayerTwoStats.Combo == 21, "Solo mode cleared hidden P2 data.");
            Click(Control("CloseDebug")); Require(!nav.DebugPanelOpen && hud.IsVisible, "Collapsing debug hid HUD.");
            nav.SetDebugControlsEnabled(false);
            Require(!nav.transform.Find("BattleNavigation/DebugToggle").gameObject.activeInHierarchy && !nav.DebugPanelOpen && hud.IsVisible, "Disabling debug affected HUD.");
            nav.SetDebugControlsEnabled(true);
            Click(GameObject.Find("PVE_BattleSession/BattleNavigation/DebugToggle").GetComponent<Button>());
            Require(score.text == "123456" && combo.text == "42", "Reopening debug did not sync values.");
            Debug.Log("BATTLE_HUD_PASS: APIs, inputs, limits, mode visibility, debug isolation.");
        }
        private static void ValidateDualPlayers(PveBattleSession session, InputField scoreInput, InputField comboInput)
        {
            var p1 = session.GetPlayerStats("P1");
            var p2 = session.GetPlayerStats("P2");
            var hud = session.GetComponent<PveBattleHud>();
            var nav = session.GetComponent<PveBattleNavigation>();
            Require(p1 == session.Stats && p1 != p2, "Players share the same stats object.");
            var p1Events = 0;
            var p2Events = 0;
            Action<decimal, int> onP1 = (_, _) => p1Events++;
            Action<decimal, int> onP2 = (_, _) => p2Events++;
            p1.Changed += onP1; p2.Changed += onP2;
            p2.SetValues(8750, 17);
            Require(p1.Score == 123456 && p1.Combo == 42 && p1Events == 0 && p2Events == 1, "P2 update leaked into P1 data/events.");
            p2.SetScore(9000); p2.SetCombo(0);
            Require(p1.Score == 123456 && p1.Combo == 42 && p2.Score == 9000 && p2.Combo == 0, "P2 setters affected P1.");
            p1.Changed -= onP1; p2.Changed -= onP2;

            p1.SetValues(long.MaxValue, int.MaxValue);
            p2.SetValues(long.MaxValue, int.MaxValue);
            ValidateSdfGeometry(session, true);
            ValidateSplitBounds(session);
            p1.SetValues(123456, 42);
            Click(Control("DebugPlayerP2"));
            Require(nav.DebugPlayerId == "P2" && scoreInput.text == long.MaxValue.ToString(), "P2 debug did not load P2 values.");
            scoreInput.text = "777"; comboInput.text = "7"; Click(Control("ApplyStats"));
            Require(p1.Score == 123456 && p1.Combo == 42 && hud.DisplayedPlayerTwoScore == "777.00" && hud.DisplayedPlayerTwoCombo == "7", "P2 debug updated wrong player.");
            scoreInput.text = ""; Click(Control("ApplyStats"));
            Require(p2.Score == 777 && p1.Score == 123456, "Invalid P2 input modified values.");
            Click(Control("ResetStats"));
            Require(p2.Score == 0 && p2.Combo == 0 && p1.Score == 123456 && p1.Combo == 42, "Selected-player reset cleared both players.");
            p2.SetValues(555, 5);
            Click(Control("ResetAllStats"));
            Require(p1.Score == 0 && p1.Combo == 0 && p2.Score == 0 && p2.Combo == 0, "New-round reset did not clear both players.");
            var invalidRejected = false;
            try { session.GetPlayerStats("P3"); } catch (ArgumentException) { invalidRejected = true; }
            Require(invalidRejected, "Invalid player ID silently targeted a player.");
            p1.SetValues(123456, 42);
            p2.SetValues(654321, 21);
            Debug.Log("DUAL_STATS_PASS: independent data/events, setters, targeted debug, selected/both resets, valid player IDs.");
        }
        private static void Click(Button button)
        {
            Require(button != null && button.interactable, "Unavailable navigation button.");
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)), button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(data, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
                $"Navigation button obstructed: {button.name}, at {data.position}, screen {Screen.width}x{Screen.height}, top hit {(hits.Count > 0 ? hits[0].gameObject.name : "none")}.");
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
        }
        private static void ValidateSdfGeometry(PveBattleSession session, bool dual = false)
        {
            Canvas.ForceUpdateCanvases();
            var root = session.transform.Find(dual ? "BattleNavigation/DualPlayerHUD" : "BattleNavigation/SinglePlayerHUD");
            var labels = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            Require(labels.Length == (dual ? 10 : 4), "Unexpected SDF HUD label count.");
            foreach (var label in labels)
            {
                label.ForceMeshUpdate(true, true);
                Require(label.font != null && label.font.name == "CinzelDecorative-Bold-SDF", "Wrong HUD font.");
                Require(label.fontSharedMaterial.shader.isSupported, "HUD shader is unsupported.");
                Require(label.mesh.vertexCount > 0 && !label.isTextTruncated,
                    $"Missing or truncated HUD glyphs: {label.text}, vertices={label.mesh.vertexCount}, truncated={label.isTextTruncated}, size={label.fontSize}, rect={label.rectTransform.rect}.");
                Require(label.renderedWidth <= label.rectTransform.rect.width + 1 && label.renderedHeight <= label.rectTransform.rect.height + 1,
                    "HUD glyphs exceed label bounds: " + label.name);
                Require(label.GetComponent<Shadow>() == null, "Legacy shadow still attached to HUD.");
            }
            Debug.Log("BATTLE_SDF_GEOMETRY_PASS: " + (dual ? "dual" : "single") + " labels render maximum values without truncation or shadows.");
        }
        private static void ValidateSplitBounds(PveBattleSession session)
        {
            var root = (RectTransform)session.transform.Find("BattleNavigation/DualPlayerHUD");
            var canvasWidth = ((RectTransform)root.parent).rect.width;
            var corners = new Vector3[4];
            // CanvasScaler's approximate logical widths for 4:3, 16:9 and 21:9.
            foreach (var width in new[] { 1663f, 1920f, 2200f })
            {
                root.sizeDelta = new Vector2(width - canvasWidth, 0);
                Canvas.ForceUpdateCanvases();
                foreach (RectTransform viewport in root)
                    foreach (var graphic in viewport.GetComponentsInChildren<Graphic>())
                    {
                        graphic.rectTransform.GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var p = viewport.InverseTransformPoint(corner);
                            var r = viewport.rect;
                            Require(p.x >= r.xMin - 1 && p.x <= r.xMax + 1 && p.y >= r.yMin - 1 && p.y <= r.yMax + 1,
                                "HUD crossed its player's viewport: " + graphic.name);
                        }
                    }
            }
            root.sizeDelta = Vector2.zero;
            Canvas.ForceUpdateCanvases();
            Debug.Log("DUAL_LAYOUT_PASS: each player's text and ornament stay inside their own half at 4:3, 16:9 and 21:9.");
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
#endif
