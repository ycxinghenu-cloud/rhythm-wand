#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PveEnvironment.Editor
{
    public static class PveBossFormSetup
    {
        public static void ConfigureInOpenScene(GameObject preview, Sprite[] normalFrames, string bossName)
        {
            var damaged = bossName == "Dementor" ? Array.Empty<Sprite>() :
                PveBossVideoPreviewSetup.ImportFrameFolder(
                    $"Assets/PVEEnvironment/BossPreview/{bossName}/DamagedFrames", $"{bossName}_Damaged_*.png");
            if (bossName != "Dementor" && damaged.Length == 0)
                throw new InvalidOperationException($"Missing damaged animation for {bossName}.");
            var controller = preview.GetComponent<PveBossFormController>() ?? preview.AddComponent<PveBossFormController>();
            controller.Configure(normalFrames, damaged, bossName == "TomRiddle" ? "Tom Riddle" : bossName);
            CreateControls(controller);
        }

        private static void CreateControls(PveBossFormController controller)
        {
            var previewRoot = GameObject.Find("PVE_Environment/PreviewOnly").transform;
            var old = previewRoot.Find("BossFormControls");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var canvasObject = new GameObject("BossFormControls", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(previewRoot, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var panel = CreateRect("Panel", canvasObject.transform, new Vector2(560, 166), Vector2.zero);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0);
            panel.pivot = new Vector2(0.5f, 0);
            panel.anchoredPosition = new Vector2(0, 24);
            panel.gameObject.AddComponent<Image>().color = new Color(0.035f, 0.045f, 0.065f, 0.95f);
            var status = CreateText("Status", panel, new Vector2(536, 30), new Vector2(0, 60), "", 18);
            var normal = CreateButton(panel, "NormalButton", "NORMAL", new Vector2(-132, 13));
            var damaged = CreateButton(panel, "DamagedButton", "BATTLE DAMAGED", new Vector2(132, 13));
            UnityEventTools.AddPersistentListener(normal.onClick, controller.SetNormalForm);
            UnityEventTools.AddPersistentListener(damaged.onClick, controller.SetDamagedForm);
            controller.BindControls(normal, damaged, status);
            var normalAttack = CreateButton(panel, "NormalAttackButton", "NORMAL ATTACK", new Vector2(-132, -43));
            var fireAttack = CreateButton(panel, "FireAttackButton", "FIRE ATTACK", new Vector2(132, -43));
            PveBossHitSetup.Configure(controller.gameObject, normalAttack, fireAttack);
            PveViewModeSetup.ConfigureInOpenScene();
            var eventSystem = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                var eventObject = new GameObject("Preview_EventSystem", typeof(EventSystem));
                eventObject.transform.SetParent(previewRoot, false);
                eventSystem = eventObject.GetComponent<EventSystem>();
            }
            if (eventSystem.GetComponent<BaseInputModule>() == null)
                eventSystem.gameObject.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }

        private static Text CreateText(string name, Transform parent, Vector2 size, Vector2 position, string value, int fontSize)
        {
            var text = CreateRect(name, parent, size, position).gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        internal static Button CreateButton(Transform parent, string name, string label, Vector2 position)
        {
            var rect = CreateRect(name, parent, new Vector2(244, 46), position);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(0.14f, 0.29f, 0.40f, 1);
            colors.highlightedColor = new Color(0.23f, 0.44f, 0.59f, 1);
            colors.pressedColor = new Color(0.08f, 0.22f, 0.34f, 1);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color(0.10f, 0.14f, 0.18f, 1);
            button.colors = colors;
            CreateText("Label", rect, new Vector2(240, 42), Vector2.zero, label, 19);
            return button;
        }

        [MenuItem("PVE Environment/Common/Install or Refresh Boss Form Controls")]
        public static void InstallAndValidate()
        {
            PveBossVideoPreviewSetup.RefreshBossPreviewInAllScenes();
            PveBossVideoPreviewSetup.ValidateAllSceneBossReferences();
            Debug.Log("BOSS_FORMS_INSTALLED: four scenes configured with normal/damaged controls; Dementor uses normal fallback.");
        }
    }
}
#endif
