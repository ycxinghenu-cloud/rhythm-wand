using System;
using System.Collections.Generic;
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

        public static void CheckLayout()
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
                    Require(Vector3.Distance(controllers[i].VirtualOriginPosition,new Vector3(0,-.42f,1.55f))<.0001f,"neutral grip preserved");
                    Require(Mathf.Abs(Vector3.Distance(controllers[i].WandTipWorldPosition,controllers[i].transform.position)-.96f)<.0001f,"smaller wand uses the real visible tip for judgement");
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
                    Require(Mathf.Abs(bottom)<.0001f&&Mathf.Abs(top-.96f)<.0001f,"wood mesh ends at grip and real judgement tip");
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
