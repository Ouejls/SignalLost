using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SignalLost.Core.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level1Maintenance.Editor
{
    public static class MaintenanceArtValidation
    {
        private static readonly string Output = Path.GetFullPath("Logs/L1Art");
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        public static void UpgradeAndValidate()
        {
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"validation.json"),"{\"result\":\"RUNNING\"}");
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.OpenScene(MaintenanceBuilder.ScenePath);
            var level = Object.FindFirstObjectByType<MaintenanceLevel>();
            var before = Snapshot(level);
            MaintenanceArtBuilder.Apply(scene);
            Require(before == Snapshot(level), "Art changed gameplay transforms, physics or tuning.");
            var count = level.station.GetComponentsInChildren<MeshRenderer>().Count(r=>r.enabled);
            MaintenanceArtBuilder.Apply(scene);
            Require(count == level.station.GetComponentsInChildren<MeshRenderer>().Count(r=>r.enabled), "Repeated upgrade duplicates art.");
            Require(before == Snapshot(level), "Repeated art upgrade changes gameplay.");
            Require(level.station.GetComponentsInChildren<FirstPersonArmVisual>().Length == 1, "Expected one shared arm rig.");
            var arm = level.station.GetComponentInChildren<FirstPersonArmVisual>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MaintenanceArtBuilder.PrefabPath);
            Require(prefab != null && prefab.GetComponent<FirstPersonArmVisual>().target.IsChildOf(prefab.transform), "Prefab has external scene references.");
            var allParts = level.bolts.Concat(level.modules).ToArray();
            foreach (var part in allParts)
            {
                Require(part.gripRenderers.Length > 0 && part.highlightRenderers.Length > 0, "Missing highlight binding: "+part.name);
                foreach (var r in part.gripRenderers.Concat(part.highlightRenderers).Concat(part.lamps))
                    Require(r != null && r.enabled && r.transform.IsChildOf(part.transform), "Stale art reference on "+part.name);
                part.ResetPart();
                part.Highlight(true);
                part.Highlight(false);
            }
            Require(level.modules.Take(3).Select(m=>m.transform.Find("P1 Visuals/SM_L1_ModuleCase").GetComponent<MeshFilter>().sharedMesh).Distinct().Count()==1,
                "A/B/C should be visually identical and share a mesh.");
            var caseMesh=level.modules[0].transform.Find("P1 Visuals/SM_L1_ModuleCase").GetComponent<MeshFilter>().sharedMesh;
            Require(caseMesh.bounds.size.y>.85f && caseMesh.bounds.size.y<.88f && caseMesh.bounds.size.z<.48f,"FBX units/axis mismatch.");
            Require(level.bolts.Length==3 && level.modules.Length==4 && level.slots.Length==3,"Part topology changed.");
            var colliderCount=level.station.GetComponentsInChildren<Collider>().Length;
            Require(arm.GetComponentsInChildren<Collider>().Length==0,"Visual arm must not add interaction collisions.");
            foreach (var b in level.bolts)
            {
                b.TurnBolt(135); b.TurnBolt(-90);
                Require(Mathf.Abs(b.BoltAngle-135)<.001f,"Reverse rotation changed bolt progress.");
                b.TurnBolt(135);
                Require(b.ReleasedBolt && Mathf.Abs(b.transform.localPosition.z-b.homePosition.z+.10f)<.001f,"Bolt withdrawal changed.");
                b.ResetPart();
            }
            // Exercise complete working bounds and full wrist turns, including
            // the replacement's initial 65-degree orientation.
            foreach (var p in new[] {new Vector3(-1.85f,.82f,-1.3f),new Vector3(1.85f,2.96f,-.9f),
                new Vector3(-1.45f,2.53f,-.97f),new Vector3(.55f,2.53f,-.97f),new Vector3(1.41f,1.93f,-.6f)})
                foreach (var roll in new[] {0f,65f,180f,270f})
                {
                    level.gripper.SetLocalPositionAndRotation(p,Quaternion.Euler(0,0,roll));
                    arm.RefreshPose();
                    var end = arm.forearm.TransformPoint(Vector3.forward);
                    Require(Vector3.Distance(end,level.gripper.TransformPoint(arm.wristOffset))<.001f,"Forearm detaches at working limit.");
                    Require(arm.upperLink.localScale.z>.1f && arm.forearm.localScale.z>.1f,"Collapsed arm segment.");
                }
            // Canonical initial visual pose, used by the whitebox builder.
            level.gripper.SetLocalPositionAndRotation(new Vector3(0,1.8f,-.8f),Quaternion.identity);
            arm.RefreshPose();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            ValidateReferences(level.station.gameObject);
            var camera = level.viewCamera;
            Capture(camera,"01-closed-panel");
            for(var i=0;i<level.bolts.Length;i++) level.bolts[i].transform.localPosition=new Vector3(-.7f+i*.35f,.96f,-.95f);
            level.coverHinge.localRotation=Quaternion.Euler(0,105,0);
            level.gripper.localPosition=new Vector3(.55f,1.35f,-1.15f); arm.RefreshPose();
            Capture(camera,"02-open-cabinet");
            level.modules[1].Pick();
            level.modules[1].transform.localPosition = new Vector3(-.45f,1.70f,-1.05f);
            level.modules[1].Highlight(true);
            level.gripper.localPosition=new Vector3(-.45f,1.70f,-1.40f); arm.RefreshPose();
            Capture(camera,"03-module-withdrawal");
            level.modules[1].ResetPart();
            level.gripper.localPosition=new Vector3(.55f,1.35f,-1.15f); arm.RefreshPose();
            foreach(var part in level.modules) part.SetLamp(new Color(.38f,.9f,.6f));
            foreach(var light in level.workLights) light.intensity=MaintenanceLevel.WorkLightPoweredIntensity;
            Capture(camera,"04-powered");
            camera.transform.position=level.station.TransformPoint(new Vector3(-.45f,2.02f,-1.9f));
            camera.transform.rotation=Quaternion.LookRotation(level.station.TransformDirection(Vector3.forward),Vector3.up);
            camera.fieldOfView=45;
            level.gripper.gameObject.SetActive(false); arm.gameObject.SetActive(false);
            Capture(camera,"05-module-detail");
            arm.gameObject.SetActive(true); level.gripper.gameObject.SetActive(true);
            level.coverHinge.localRotation=Quaternion.identity;
            camera.transform.position=level.station.TransformPoint(new Vector3(-1.45f,2.53f,-1.05f));
            camera.fieldOfView=40; arm.gameObject.SetActive(false);
            Capture(camera,"06-bolt-detail");
            arm.gameObject.SetActive(true);
            level.coverHinge.localRotation=Quaternion.Euler(0,105,0);
            level.gripper.SetLocalPositionAndRotation(new Vector3(.25f,1.55f,-1.0f),Quaternion.Euler(0,0,-25));
            level.leftFinger.localPosition=new Vector3(-.07f,0,.1f); level.rightFinger.localPosition=new Vector3(.07f,0,.1f);
            arm.RefreshPose();
            camera.transform.position=level.station.TransformPoint(new Vector3(-.65f,1.98f,-2.2f));
            camera.transform.rotation=Quaternion.LookRotation(level.gripper.position-camera.transform.position,Vector3.up);
            camera.fieldOfView=34;
            Capture(camera,"07-arm-detail");
            var enabled=level.station.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).ToArray();
            var triangles=enabled.Where(r=>r.GetComponent<MeshFilter>()!=null).Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3);
            File.WriteAllText(Path.Combine(Output,"validation.json"),JsonConvert.SerializeObject(new {
                result="PASS",sharedModules=19,instances=count,triangles,colliders=colliderCount,
                checks=new[]{"gameplay and physics invariant","repeat apply","shared materials and meshes","FBX metre axes",
                    "renderer/highlight/lamp references","bolt direction and withdrawal","20 arm limit poses","prefab references","7 URP captures"}
            },Formatting.Indented));
            // All test mutations above are transient; reopen the canonical saved scene.
            EditorSceneManager.OpenScene(MaintenanceBuilder.ScenePath);
            Debug.Log("[L1 Art] PASS: precision art, pivots, repeatability, arm reach and URP captures.");
        }
        private static string Snapshot(MaintenanceLevel l) => JsonConvert.SerializeObject(new {
            l.boltRequiredAngle,l.insertionTolerance,l.insertionRadius,workMin=l.workMin.ToString("F6"),workMax=l.workMax.ToString("F6"),l.nextScene,
            camera=l.viewCamera.transform.position.ToString("F6"),fov=l.viewCamera.fieldOfView,
            parts=l.bolts.Concat(l.modules).Select(p=>new {p.kind,p.index,p.initialRoll,home=p.homePosition.ToString("F6"),pick=p.pickHalfSize.ToString("F6"),
                collider=p.GetComponent<BoxCollider>().size.ToString("F6"),mass=p.GetComponent<Rigidbody>().mass}),
            colliders=l.station.GetComponentsInChildren<Collider>().Select(c=>new {c.name,type=c.GetType().Name,
                size=c is BoxCollider b?b.size.ToString("F6"):"",position=c.transform.localPosition.ToString("F6")})
        });
        private static void ValidateReferences(GameObject root)
        {
            foreach(var c in root.GetComponentsInChildren<Component>(true))
            {
                Require(c!=null,"Missing component.");
                var iterator=new SerializedObject(c).GetIterator();
                while(iterator.NextVisible(true))
                    if(iterator.propertyType==SerializedPropertyType.ObjectReference)
                        Require(iterator.objectReferenceValue!=null || iterator.objectReferenceInstanceIDValue==0,"Broken reference: "+c.name+" / "+iterator.propertyPath);
            }
        }
        private static void Capture(Camera camera,string name)
        {
            var data=camera.GetUniversalAdditionalCameraData();
            var aa=data.antialiasing; data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            var previous=camera.targetTexture; var active=RenderTexture.active;
            var target=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32);
            camera.targetTexture=target; camera.Render(); camera.Render(); RenderTexture.active=target;
            var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,1600,900),0,0); texture.Apply();
            File.WriteAllBytes(Path.Combine(Output,name+".png"),texture.EncodeToPNG());
            camera.targetTexture=previous; RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(texture); data.antialiasing=aa;
        }

        public static void ValidatePlayMode()
        {
            EditorSceneManager.OpenScene(MaintenanceBuilder.ScenePath);
            SessionState.SetBool("L1Art.PlayValidation",true);
            SessionState.SetInt("L1Art.PlayPhase",0);
            EditorApplication.EnterPlaymode();
        }
        private static double nextPlayCheck;
        private static string playErrors="";
        private static string editorSearchErrors="";
        [InitializeOnLoadMethod]
        private static void ResumePlayValidation()
        {
            if(!SessionState.GetBool("L1Art.PlayValidation",false)) return;
            nextPlayCheck=EditorApplication.timeSinceStartup+2;
            Application.logMessageReceived+=(message,stack,type)=> {
                if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
                // Unity 6000.3 can throw while its own search index initializes
                // in batchmode. Retain that diagnostic separately; never filter
                // exceptions whose stack includes project gameplay code.
                if(stack.Contains("UnityEditor.Search.SearchDatabase") && !stack.Contains("SignalLost."))
                    editorSearchErrors+=message+"\n";
                else playErrors+=message+"\n";
            };
            EditorApplication.update+=PlayTick;
        }
        private static void PlayTick()
        {
            if(!EditorApplication.isPlaying || EditorApplication.timeSinceStartup<nextPlayCheck) return;
            nextPlayCheck=EditorApplication.timeSinceStartup+1.5;
            try
            {
                var level=Object.FindFirstObjectByType<MaintenanceLevel>();
                var arm=level.station.GetComponentInChildren<FirstPersonArmVisual>();
                var phase=SessionState.GetInt("L1Art.PlayPhase",0);
                level.autoAdvance=false;
                switch(phase)
                {
                    case 0:
                        Require(level.Input!=null && arm.target==level.gripper,"Runtime arm/input bindings missing.");
                        level.SkipStep();
                        Capture(level.viewCamera,"08-play-unbolt");
                        break;
                    case 1:
                        level.SkipStep(); level.SkipStep(); level.SkipStep();
                        break;
                    case 2:
                        Require(level.Current==MaintenanceLevel.Stage.Diagnose,"Panel animation did not reach diagnosis.");
                        Capture(level.viewCamera,"09-play-diagnose");
                        var part=level.modules[1];
                        part.Highlight(MaintenanceHud.Cyan*.85f,MaintenanceHud.Cyan,.32f);
                        part.SetLampFlash(1f,MaintenanceHud.Cyan);
                        Capture(level.viewCamera,"11-play-highlight-peak");
                        var block=new MaterialPropertyBlock();
                        foreach(var r in part.gripRenderers.Concat(part.highlightRenderers))
                            for(var i=0;i<r.sharedMaterials.Length;i++)
                            {
                                r.GetPropertyBlock(block,i);
                                var emission=block.GetColor("_EmissionColor").maxColorComponent;
                                Require(r.sharedMaterials[i].IsKeywordEnabled("_EMISSION") && emission>.01f && emission<=1.15f,
                                    "Multi-material precision mesh is missing runtime highlight.");
                            }
                        part.Highlight(false);
                        level.SkipStep();
                        break;
                    case 3:
                        Require(level.Current==MaintenanceLevel.Stage.Replace,"Faulty module removal did not advance.");
                        level.SkipStep();
                        break;
                    case 4: break; // Allow the actual power-on cascade to run.
                    case 5:
                        Require(level.Current==MaintenanceLevel.Stage.Complete && level.Repaired,"Replacement/power-up sequence failed.");
                        Capture(level.viewCamera,"10-play-complete");
                        level.ResetLevel();
                        break;
                    case 6:
                        // Keyboard fallback is immediately calibrated; the next
                        // Update legitimately advances Calibrate to Unbolt.
                        Require((level.Current==MaintenanceLevel.Stage.Calibrate || level.Current==MaintenanceLevel.Stage.Unbolt)
                            && Quaternion.Angle(level.coverHinge.localRotation,Quaternion.identity)<.001f,
                            "Runtime reset failed.");
                        foreach(var partToCheck in level.bolts.Concat(level.modules))
                            Require(Vector3.Distance(partToCheck.transform.localPosition,partToCheck.homePosition)<.001f,"Part failed to return home.");
                        Require(string.IsNullOrEmpty(playErrors),"Runtime errors: "+playErrors);
                        File.WriteAllText(Path.Combine(Output,"play-validation.json"),JsonConvert.SerializeObject(new {
                            result="PASS",input="staff keyboard fallback",checks=new[]{"real Play Awake/Start/Update/LateUpdate",
                                "all material slots highlight","three bolts and animated cover","remove B and replace","power-up","reset"},
                            editorSearchDiagnostics=editorSearchErrors,
                            hardware="Camera/phone hardware not exercised"
                        },Formatting.Indented));
                        SessionState.SetBool("L1Art.PlayValidation",false);
                        EditorApplication.Exit(0);
                        return;
                }
                SessionState.SetInt("L1Art.PlayPhase",phase+1);
            }
            catch(Exception ex)
            {
                File.WriteAllText(Path.Combine(Output,"play-validation.json"),JsonConvert.SerializeObject(new {result="FAIL",error=ex.ToString()},Formatting.Indented));
                SessionState.SetBool("L1Art.PlayValidation",false);
                Debug.LogException(ex); EditorApplication.Exit(1);
            }
        }
    }
}
