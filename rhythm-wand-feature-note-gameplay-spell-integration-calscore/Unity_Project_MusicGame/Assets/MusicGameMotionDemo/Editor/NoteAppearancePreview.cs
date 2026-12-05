using System.IO;
using MusicGame.MotionDemo.Notes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace MusicGame.MotionDemo.Editor
{
    /// <summary>Render the actual wand meshes to a PNG without opening or editing the game scene.</summary>
    public static class NoteAppearancePreview
    {
        public static void BuildAndRender()
        {
            BrowserControlChecks.Build();
            Render();
        }
        public static void Render()
        {
            // Only a separate batch process may replace its temporary, unsaved scene.
            if(!Application.isBatchMode) throw new System.InvalidOperationException("Run this preview with Unity -batchmode.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var target=new RenderTexture(1000,1000,24,RenderTextureFormat.ARGB32);
            var texture=new Texture2D(1000,1000,TextureFormat.RGB24,false);
            var oldTarget=RenderTexture.active;
            try
            {
                var camera=new GameObject("Appearance preview camera").AddComponent<Camera>();
                camera.transform.position=new Vector3(0,.48f,-3);
                camera.orthographic=true;camera.orthographicSize=.62f;
                camera.backgroundColor=new Color(.025f,.025f,.052f);
                camera.clearFlags=CameraClearFlags.SolidColor;
                var light=new GameObject("Appearance preview light").AddComponent<Light>();
                light.type=LightType.Directional;light.intensity=1.2f;
                light.transform.rotation=Quaternion.Euler(35,-35,0);
                var one=new GameObject("Neutral grip");one.transform.position=new Vector3(-.30f,0,0);
                CarvedWandVisual.Create(one.transform,"Wooden wand front",.96f,.045f,0);
                var two=new GameObject("Rotated grip");two.transform.position=new Vector3(.12f,.01f,0);
                two.transform.rotation=Quaternion.Euler(0,120,-12);
                CarvedWandVisual.Create(two.transform,"Wooden wand rotated",.96f,.045f,0);
                target.Create();
                RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=target});
                RenderTexture.active=target;
                texture.ReadPixels(new Rect(0,0,1000,1000),0,0);texture.Apply();
                string output=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Build/NoteAppearance.png"));
                Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllBytes(output,texture.EncodeToPNG());
                Debug.Log("NOTE_APPEARANCE_PREVIEW: "+output);
            }
            finally
            {
                RenderTexture.active=oldTarget;target.Release();
                Object.DestroyImmediate(target);Object.DestroyImmediate(texture);
            }
        }
    }
}
