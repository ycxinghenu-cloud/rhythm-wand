using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    /// <summary>Checks the current browser-controlled split-screen scene without binding UDP.</summary>
    public static class MotionDemoFirstPersonChecks
    {
        public static void Run()
        {
            try { CheckLayout(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void CheckLayout(bool validateLegacyChartReach=true)
        {
            var demo = new GameObject("Browser split-screen regression check");
            demo.SetActive(false);
            var existingLights = new HashSet<Light>(UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None));
            var existingCameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            var cameraEnabled = new bool[existingCameras.Length];
            for (int i=0;i<existingCameras.Length;i++) cameraEnabled[i]=existingCameras[i].enabled;
            try
            {
                var bootstrap=demo.AddComponent<MotionDemoBootstrap>();
                typeof(MotionDemoBootstrap).GetMethod("Start",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(bootstrap,null);
                var controllers=demo.GetComponentsInChildren<BrowserWandController>(true);
                var cameras=demo.GetComponentsInChildren<Camera>(true);
                Require(controllers.Length==2 && cameras.Length==2,"two browser players and cameras");
                Require(cameras[0].rect==new Rect(0,0,.5f,1) && cameras[1].rect==new Rect(.5f,0,.5f,1),"split-screen viewports");
                for (int i=0;i<2;i++)
                {
                    Require(cameras[i].transform.localPosition==Vector3.zero,"camera origin preserved");
                    Require((cameras[i].cullingMask & (1<<controllers[i].gameObject.layer))!=0,"own wand visible");
                    Require((cameras[i].cullingMask & (1<<controllers[1-i].gameObject.layer))==0,"other player hidden");
                    Require(Vector3.Distance(controllers[i].VirtualOriginPosition,new Vector3(0,-.43f,1.55f))<.0001f,"handle moves slightly below the lower-middle resting position");
                    Require(Quaternion.Angle(controllers[i].transform.localRotation,Quaternion.identity)<.001f,"original upright neutral pose restored");
                    Require(Mathf.Abs(Vector3.Distance(controllers[i].WandTipWorldPosition,controllers[i].transform.position)-.64f)<.0001f,"two-thirds wand uses the real visible tip for judgement");
                    // Change only the grip, not the camera or guide.
                    cameras[i].aspect=800f/900f;
                    var guideBottom=controllers[i].transform.parent.TransformPoint(new Vector3(0,-4.35f*Mathf.Sqrt(1-.9f*.9f),4.35f*.9f));
                    float middle=(.5f+cameras[i].WorldToViewportPoint(guideBottom).y)*.5f;
                    float gripY=cameras[i].WorldToViewportPoint(controllers[i].transform.position).y;
                    Require(gripY<middle-.02f && gripY>middle-.03f,
                        "handle base moves down by about 2.3 percent of viewport height");
                    // With weaker tilt assistance, upper targets also use the existing
                    // acceleration-driven hand translation. Check the required planar
                    // offset, rather than claim that rotation alone reaches every target.
                    var chart=JsonUtility.FromJson<Notes.NoteChart>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath,"Notes/practice-notes.json")));
                    var reach=(Vector2)typeof(BrowserWandController).GetField("tiltReach",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(controllers[i]);
                    Require(reach==new Vector2(.15f,.25f),"runtime controller uses reduced tilt assistance");
                    var reachable=new List<Vector3>();
                    var origin=BrowserPoseMapper.ToUnity(0,55,0);
                    for(int heading=-55;heading<=55;heading+=2)
                        for(int pitch=-55;pitch<=55;pitch+=2)
                        {
                            var q=Quaternion.Inverse(origin)*BrowserPoseMapper.ToUnity(heading,55+pitch,0);
                            var tip=controllers[i].transform.position+
                                BrowserWandController.GripAssist(q,reach)+q*Vector3.up*.64f;
                            var uv=cameras[i].WorldToViewportPoint(tip);
                            if(uv.z>0) reachable.Add(tip);
                        }
                    // The imported chart keeps its author's full coordinates by user choice.
                    // Its physical reach is a playtest question, not the old practice-chart contract.
                    foreach(var note in validateLegacyChartReach ? chart.notes : new Notes.NoteDefinition[0])
                    {
                        float nearest=float.PositiveInfinity;
                        foreach(var tip in reachable)
                        {
                            float depth=cameras[i].WorldToViewportPoint(tip).z;
                            var target=cameras[i].ViewportToWorldPoint(new Vector3(note.x,note.y,depth));
                            nearest=Mathf.Min(nearest,Vector3.Distance(target,tip));
                        }
                        Require(nearest<=.25f,
                            "target centre geometrically reachable with weak tilt plus at most 0.25 planar hand offset: "+note.id);
                    }
                    var model=controllers[i].GetComponentInChildren<CarvedWandVisual>(true);
                    Require(model!=null,"carved wood model replaces primitive wand");
                    float bottom=float.PositiveInfinity,top=float.NegativeInfinity;
                    foreach(var mesh in model.GetComponentsInChildren<MeshFilter>(true))
                    {
                        Require(mesh.sharedMesh!=null&&mesh.sharedMesh.vertexCount>0,"wood mesh exists");
                        Require(mesh.gameObject.layer==controllers[i].gameObject.layer,"wood inherits player visibility layer");
                        foreach(var vertex in mesh.sharedMesh.vertices)
                        {
                            float y=controllers[i].transform.InverseTransformPoint(mesh.transform.TransformPoint(vertex)).y;
                            bottom=Mathf.Min(bottom,y);top=Mathf.Max(top,y);
                        }
                    }
                    Require(Mathf.Abs(bottom)<.0001f&&Mathf.Abs(top-.64f)<.0001f,"wood mesh ends at grip and real judgement tip");
                    var shader=Resources.Load<Shader>("RhythmWandCarvedWood");
                    Require(shader!=null&&!ShaderUtil.ShaderHasError(shader),"URP wood shader imports without errors");
                }
                Require(demo.GetComponentsInChildren<DirectionNoteScheduler>(true).Length==0,"default preview retains its existing uncluttered layout");
                Debug.Log("FIRST_PERSON_CHECKS_PASS: browser players, split-screen, layers, grip, carved mesh bounds, tip and wood shader");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(demo);
                foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (!existingLights.Contains(light)) UnityEngine.Object.DestroyImmediate(light.gameObject);
                for (int i=0;i<existingCameras.Length;i++) if(existingCameras[i]!=null) existingCameras[i].enabled=cameraEnabled[i];
            }
        }

        private static void Require(bool value,string reason)
        {
            if(!value) throw new Exception("FIRST PERSON CHECK FAILED: "+reason);
        }
    }
}
