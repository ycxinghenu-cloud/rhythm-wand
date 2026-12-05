#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PveEnvironment.Editor
{
    [CustomEditor(typeof(PveBossFormController))]
    public sealed class PveBossFormControllerEditor : UnityEditor.Editor
    {
        private bool showResources;

        public override void OnInspectorGUI()
        {
            var controller = (PveBossFormController)target;
            EditorGUILayout.LabelField("Boss 形态", controller.IsDamaged ? "战损形态" : "正常形态");
            EditorGUILayout.LabelField("动画帧数", $"正常 {controller.NormalFrameCount} / 战损 {controller.DamagedFrameCount}");
            if (controller.UsesNormalForDamaged)
                EditorGUILayout.HelpBox("战损视频尚未提供，战损形态暂时复用正常动画。", MessageType.Info);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("正常形态", GUILayout.Height(32)))
                Switch(controller, false);
            if (GUILayout.Button("战损形态", GUILayout.Height(32)))
                Switch(controller, true);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.HelpBox("编辑模式切换显示首帧；点击 Play 后播放对应动画。Game 窗口底部也有切换按钮。", MessageType.None);
            showResources = EditorGUILayout.Foldout(showResources, "动画资源配置");
            if (showResources)
            {
                serializedObject.Update();
                EditorGUILayout.PropertyField(serializedObject.FindProperty("normalFrames"), true);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("damagedFrames"), true);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("framesPerSecond"));
                serializedObject.ApplyModifiedProperties();
            }
        }

        private static void Switch(PveBossFormController controller, bool damaged)
        {
            Undo.RecordObjects(new Object[] { controller, controller.GetComponent<PveBossFrameAnimator>(),
                controller.GetComponent<SpriteRenderer>() }, "Switch Boss Form");
            if (damaged) controller.SetDamagedForm(); else controller.SetNormalForm();
            if (!Application.isPlaying)
            {
                EditorUtility.SetDirty(controller);
                EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
                SceneView.RepaintAll();
            }
        }
    }
}
#endif
