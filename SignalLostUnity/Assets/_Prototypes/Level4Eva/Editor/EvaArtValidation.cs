using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SignalLost.Core.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level4Eva.Editor
{
    public static class EvaArtValidation
    {
        private static readonly string Output=Path.GetFullPath("Logs/L3Art");
        private static void Require(bool condition,string message)
        {
            if(!condition) throw new InvalidOperationException(message);
        }
        public static void UpgradeAndValidate()
        {
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"validation.json"),"{\"result\":\"RUNNING\"}");
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(Level4EvaBuilder.ScenePath);
            var level=Object.FindFirstObjectByType<EvaLevel>();
            var before=Snapshot(level);
            EvaArtBuilder.Apply(scene);
            Require(before==Snapshot(level),"Art changed gameplay pivots, lens, colliders or tuning.");
            var count=Renderers(scene);
            var collisionCount=Object.FindFirstObjectByType<EvaArtPresentation>().GetComponentsInChildren<Collider>().Length;
            EvaArtBuilder.Apply(scene);
            Require(count==Renderers(scene),"Repeated application duplicates meshes.");
            Require(collisionCount==Object.FindFirstObjectByType<EvaArtPresentation>().GetComponentsInChildren<Collider>().Length,"Repeated application duplicates collision surfaces.");
            Require(before==Snapshot(level),"Repeated application changed gameplay.");
            Require(Mathf.Approximately(level.viewCamera.fieldOfView,65),"Expected 65-degree composition lens.");
            Require(level.All.Count()==8,"Expected eight existing interactive structures.");
            Require(level.ring.progressRenderers.Length==12,"Expected twelve independent 30-degree progress lamps.");
            Require(level.baffleHintRenderers.Length==2,"Missing legacy optional baffle hints.");
            Require(level.shaftSlide.gripRenderers.SequenceEqual(level.shaftTwist.gripRenderers),"Spindle and collar must share their grip.");
            foreach(var p in level.All)
            {
                Require(p.gripRenderers.Length>0 && p.highlightRenderers.Length>0,"Missing interaction art: "+p.name);
                foreach(var r in p.gripRenderers.Concat(p.highlightRenderers).Concat(p.statusRenderers).Concat(p.progressRenderers))
                    Require(r!=null&&r.enabled,"Stale or disabled renderer on "+p.name);
                p.ResetStructure(); p.Highlight(EvaPalette.Prompt,EvaPalette.Prompt,1);
                p.Highlight(Color.black);
                foreach(var renderer in p.highlightRenderers)
                    for(var index=0;index<renderer.sharedMaterials.Length;index++)
                    {
                        var block=new MaterialPropertyBlock(); renderer.GetPropertyBlock(block,index);
                        Require(block.GetColor("_BaseColor")==renderer.sharedMaterials[index].GetColor("_BaseColor"),"Highlight erased a material finish: "+renderer.name);
                    }
            }
            var coverMesh=level.cover.transform.Find("P1 Visuals/SM_EVA_ServiceCover").GetComponent<MeshFilter>().sharedMesh;
            Require(Mathf.Abs(coverMesh.bounds.size.x-.92f)<.02f&&Mathf.Abs(coverMesh.bounds.size.y-.64f)<.02f&&coverMesh.bounds.size.z<.10f,
                "FBX metre/axis conversion mismatch.");
            foreach(var p in level.All)
            {
                var position=p.transform.localPosition; var rotation=p.transform.localRotation;
                p.Advance(p.travel*.5f);
                Require(Mathf.Abs(p.Fraction-.5f)<.001f,"Midpoint progression failed: "+p.name);
                p.Complete(); Require(p.Done&&Mathf.Abs(p.Fraction-1)<.001f,"Completion failed: "+p.name);
                p.ResetStructure();
                Require(Vector3.Distance(p.transform.localPosition,position)<.0001f&&Quaternion.Angle(p.transform.localRotation,rotation)<.01f,"Reset changed pivot: "+p.name);
            }
            // Above movement checks exercise existing code with replacement renderer arrays.
            var art=Object.FindFirstObjectByType<EvaArtPresentation>();
            Require(art!=null&&art.rotorA!=null&&art.rotorB!=null&&Mathf.Approximately(art.rotorRpm,1.8f),"Missing counter-rotating station context.");
            Require(art.arm!=null&&art.arm.target==level.gripper,"Shared arm no longer follows gameplay target.");
            ValidateDepthAndFeedback(art,level);
            ValidateStationCollision(art,level);
            Require(art.arm.GetComponentsInChildren<Collider>(true).Length==0,"Arm visuals must not block the robot.");
            foreach(var point in new[]{new Vector3(-1.3f,-.85f,-.4f),new Vector3(1.3f,.85f,-.21f),new Vector3(0,0,-.235f)})
                foreach(var roll in new[]{0f,90f,180f,360f})
                {
                    level.gripper.SetPositionAndRotation(point,Quaternion.Euler(0,0,roll)); art.arm.RefreshPose();
                    Require(Vector3.Distance(art.arm.forearm.TransformPoint(Vector3.forward),level.gripper.TransformPoint(art.arm.wristOffset))<.001f,"Arm detaches at a working limit.");
                }
            level.gripper.SetPositionAndRotation(new Vector3(.5f,-.4f,-.4f),Quaternion.identity); art.arm.RefreshPose();
            // Capture transient poses only after saving the canonical tuned scene.
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            foreach(var root in scene.GetRootGameObjects()) ValidateReferences(root);
            var camera=level.viewCamera;
            level.robot.SetPose(-EvaRobot.RotCW(level.startView,level.startRoll),level.startRoll);
            Capture(camera,"01-start-alignment");
            level.robot.SetPose(Vector2.zero,0);
            art.arm.gameObject.SetActive(false); level.gripper.gameObject.SetActive(false);
            art.RefreshFeedback();
            Capture(camera,"02-working-panel");
            foreach(var p in level.knobs) p.Complete(); level.cover.Complete(); art.RefreshFeedback();
            Capture(camera,"03-module-exposed");
            level.module.Complete(); art.RefreshFeedback(2); Capture(camera,"13-sector-powered");
            level.baffle.Complete(); art.RefreshFeedback(3.1f); Capture(camera,"14-reserve-extracted");
            level.ring.Advance(180); art.RefreshFeedback(2); Capture(camera,"04-ring-and-spindle");
            level.ring.Complete(); art.RefreshFeedback(2); Capture(camera,"15-reserve-deployed");
            level.shaftSlide.Complete(); level.shaftTwist.Complete(); art.RefreshFeedback(3);
            Capture(camera,"09-restored-array");
            art.SetRotorPhase(90); Capture(camera,"10-rotor-quarter-turn"); art.SetRotorPhase(0);
            camera.transform.SetPositionAndRotation(new Vector3(0,.15f,-1.1f),Quaternion.identity);
            camera.fieldOfView=55; Capture(camera,"05-mechanism-detail");
            camera.transform.SetPositionAndRotation(new Vector3(-2,1,-5),Quaternion.Euler(-8,-28,0));
            camera.fieldOfView=70; Capture(camera,"06-station-context");
            camera.transform.position=new Vector3(65,44,-70);
            camera.transform.rotation=Quaternion.LookRotation(new Vector3(0,10,22)-camera.transform.position);
            camera.fieldOfView=55; Capture(camera,"16-unified-bay-overview");
            var stationCenter=art.rotorA.parent.TransformPoint(new Vector3(-218,-10,10));
            camera.transform.position=stationCenter+new Vector3(350,260,-650);
            camera.transform.rotation=Quaternion.LookRotation(stationCenter-camera.transform.position);
            camera.orthographic=true; camera.orthographicSize=360; camera.farClipPlane=2000;
            Capture(camera,"12-full-station-overview");
            var meshes=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>(true)).Where(r=>r.enabled&&r.GetComponent<MeshFilter>()!=null).ToArray();
            File.WriteAllText(Path.Combine(Output,"validation.json"),JsonConvert.SerializeObject(new{
                result="PASS",instances=count,triangles=meshes.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3),
                checks=new[]{"gameplay/lens/collider invariants","repeat apply","FBX metre axes","eight structures advance-complete-reset",
                    "shared spindle/collar grip","twelve progress lamps","highlight bindings","twelve arm limit poses","swept station collisions for thrust and reaction motion",
                    "ring normal and fixed centers","whole station dimensions and physical panel mount","shared spine saddles, damaged A and full-size reserve B","reserve standby-power-extract-unfold-calibrate sequence","twelve URP captures","asset references"}
            },Formatting.Indented));
            EditorSceneManager.OpenScene(Level4EvaBuilder.ScenePath);
            Debug.Log("[L3 Art] PASS: invariants, mechanisms, shared arm and URP captures.");
        }
        private static void ValidateDepthAndFeedback(EvaArtPresentation art,EvaLevel level)
        {
            foreach(var p in level.All) p.ResetStructure(); art.RefreshFeedback();
            foreach(var rotor in new[]{art.rotorA,art.rotorB})
            {
                var bounds=rotor.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                Require(bounds.size.x<80&&bounds.size.y>340&&bounds.size.z>340,"Ring geometry was baked in the wrong plane.");
            }
            var axis=art.rotorA.parent.TransformDirection(Vector3.right).normalized;
            var centerA=art.rotorA.position; var centerB=art.rotorB.position;
            Require(Vector3.Dot((centerB-centerA).normalized,axis)>.9999f,"Ring centers are not on their common normal axis.");
            foreach(var phase in new[]{0f,30f,90f,180f,270f})
            {
                art.SetRotorPhase(phase);
                Require(Vector3.Dot(art.rotorA.TransformDirection(Vector3.right),axis)>.9999f&&
                    Vector3.Dot(art.rotorB.TransformDirection(Vector3.right),axis)>.9999f,"Ring plane tumbles during rotation.");
                Require(Vector3.Distance(centerA,art.rotorA.position)<.001f&&Vector3.Distance(centerB,art.rotorB.position)<.001f,"Ring center orbits instead of spinning in place.");
            }
            art.SetRotorPhase(0);
            var station=art.rotorA.parent;
            Require(station.name=="SL-1 Full Station"&&station.localPosition==Vector3.zero&&station.localScale==Vector3.one,
                "Station must preserve scale and repair anchor; no displaced backdrop.");
            Require(Vector3.Distance(art.rotorA.localPosition,new Vector3(-143,-10,10))<.001f&&
                Vector3.Distance(art.rotorB.localPosition,new Vector3(-88,-10,10))<.001f,"Ring positions changed relative to station.");
            var fixedMesh=station.Find("StationWorld").GetComponentInChildren<MeshFilter>().sharedMesh;
            Require(fixedMesh.bounds.size.x>650,"Whole station (including propulsion and command ends) was not imported.");
            var layout=JObject.Parse(File.ReadAllText(Level4EvaBuilder.Root+"/Meshes/eva_layout.json"));
            Require((int)layout["comms_revision"]==6&&(int)layout["antenna_count"]==2&&(string)layout["reserve_antenna"]=="B"&&(int)layout["reflector_diameter_m"]==34&&!(bool)layout["maintenance_platform"]&&
                ((JArray)layout["shared_service_parts"]).Count==4&&((string)layout["shared_layout_sha256"]).Length==64,
                "Station and close-range bay must consume the shared twin-antenna layout.");
            var mount=art.transform.Find("World/SM_EVA_StationPanelMount");
            Require(mount!=null,"Panel has no physical support to the station spine.");
            Require(art.transform.Find("World/SM_EVA_IntegratedServiceCabinet")!=null&&
                art.transform.Find("World/SM_EVA_InspectionDeckAndAccess")==null&&
                art.transform.Find("World/SM_EVA_ReserveCassette")==null&&art.transform.Find("World/SM_EVA_ReserveStowageBay")!=null&&
                art.transform.Find("World/SM_EVA_ProtectedPowerAndDataTrunk")!=null,"Panel must attach to spine with no platform or third antenna.");
            Require(Vector3.Distance(art.antennaAssembly.localPosition,new Vector3(15,0,32))<.001f,"Reserve B lost its full-size right-hand bay.");
            var home=art.antennaAssembly.localPosition;
            Require(art.Power01==0&&art.Extension01==0&&!art.LinkReady&&art.sectorLights.All(l=>l.intensity==0),"Reserve sector is not initially powered down/stowed.");
            level.module.Advance(level.module.travel*.9f); art.RefreshFeedback(5);
            Require(art.Power01==0,"Incomplete power slider should not energize sector.");
            level.module.Complete(); art.RefreshFeedback(.4f);
            Require(art.Power01>0&&art.Power01<1,"Power-up must visibly ramp worklights.");
            art.RefreshFeedback(2);
            Require(art.Power01==1&&art.sectorLights.All(l=>l.intensity>0)&&art.Extension01==0,"Power must illuminate cabinet/area without extracting antenna.");
            level.baffle.Advance(level.baffle.travel*.9f); art.RefreshFeedback(5);
            Require(art.Extension01==0,"Unlatched baffle must not extract antenna.");
            level.baffle.Complete(); art.RefreshFeedback(1.7f);
            Require(art.Extension01>0&&art.Extension01<1&&art.Deployment01==0,"Latched release must extract folded antenna from cassette.");
            art.RefreshFeedback(2);
            Require(art.Extension01==1&&Mathf.Abs(art.antennaAssembly.localPosition.y-home.y-art.reserveTravel)<.001f,"Reserve mast failed to extend.");
            Require(Mathf.Abs(art.antennaAssembly.localPosition.z-home.z+art.reserveOutreach)<.001f,"Reflector must clear the bay before unfolding.");
            level.ring.Advance(90); art.RefreshFeedback(2);
            Require(Mathf.Abs(art.Deployment01-.25f)<.001f&&!art.LinkReady,"Quarter-turn must deploy a quarter of the reflector without acquiring link.");
            level.ring.Advance(90); art.RefreshFeedback(2);
            Require(Mathf.Abs(art.Deployment01-.5f)<.001f,"Half-turn must deploy half of the reflector.");
            level.ring.Complete(); art.RefreshFeedback(2);
            Require(art.Deployment01==1&&art.Calibration01==0,"Full ring turn deploys but does not calibrate.");
            level.shaftSlide.Complete(); level.shaftTwist.Advance(30); art.RefreshFeedback(3);
            Require(art.Calibration01==0,"Incomplete bayonet must not start calibration.");
            level.shaftTwist.Complete(); art.RefreshFeedback(.6f);
            Require(art.Calibration01>0&&art.Calibration01<1&&!art.LinkReady,"Locked bayonet must execute a timed acquisition sweep.");
            art.RefreshFeedback(3);
            Require(art.LinkReady,"Calibration completion did not enable reserve link.");
            var lamp=new MaterialPropertyBlock(); art.linkLamps[0].GetPropertyBlock(lamp);
            Require(lamp.GetColor("_EmissionColor").g>.5f,"Acquired link lamp did not turn green.");
            Require(art.reflectorPetals.Length==12&&art.petalAxes.Length==12,"Full-size reserve requires twelve folding petals.");
            var reflectorBounds=new Bounds(Vector3.zero,Vector3.zero);
            foreach(var petal in art.reflectorPetals)
                foreach(var vertex in petal.GetComponentInChildren<MeshFilter>().sharedMesh.vertices)
                    reflectorBounds.Encapsulate(art.antennaAssembly.InverseTransformPoint(petal.GetComponentInChildren<MeshFilter>().transform.TransformPoint(vertex)));
            Require(reflectorBounds.size.x>33.8f&&reflectorBounds.size.y>33.8f,"Reserve B is not a 34 m reflector.");
            var end=art.antennaAssembly.localRotation; art.RefreshFeedback(3);
            Require(Quaternion.Angle(end,art.antennaAssembly.localRotation)<.01f,"Calibration retriggers after completion.");
            foreach(var part in level.All) part.ResetStructure(); art.RefreshFeedback();
            Require(art.Power01==0&&art.Extension01==0&&art.Deployment01==0&&art.Calibration01==0&&
                Vector3.Distance(art.antennaAssembly.localPosition,home)<.001f,"Reserve sequence does not reset to stowed low-power state.");
        }

        private static void ValidateStationCollision(EvaArtPresentation art,EvaLevel level)
        {
            var robot=level.robot;
            Require(robot.stationCollisionRoot==art.transform,"Robot is not querying station collisions.");
            var colliders=art.GetComponentsInChildren<MeshCollider>();
            Require(colliders.Length>15&&colliders.All(c=>c.sharedMesh!=null&&c.enabled&&!c.isTrigger),"Missing usable station collision surfaces.");
            Physics.SyncTransforms();
            Require(Physics.RaycastAll(new Vector3(15,0,20),Vector3.forward,20).Any(h=>h.collider.transform.IsChildOf(art.transform)),
                "Full-size reserve bay has no physical front wall.");
            var aperture=art.rotorA.TransformPoint(new Vector3(-30,100,70));
            Require(!Physics.RaycastAll(aperture,art.rotorA.right,60).Any(h=>h.collider.transform.IsChildOf(art.rotorA)),
                "Ring collision filled the open aperture with a solid box.");
            var home=robot.Position; var roll=robot.Roll;
            var wall=new GameObject("Validation collision wall"); wall.transform.SetParent(art.transform,false);
            wall.transform.position=new Vector3(1.3f,0,-robot.Distance);
            wall.AddComponent<BoxCollider>().size=new Vector3(.2f,8,3);
            Physics.SyncTransforms();
            robot.SetPose(Vector2.zero,0); robot.Displace(new Vector2(100,1));
            Require(robot.Position.x>.7f&&robot.Position.x<.86f&&robot.Position.y>.9f,"Reaction sweep tunneled through wall or lost tangential motion.");
            robot.SetPose(Vector2.zero,0); robot.Fly(Vector2.right,0,10);
            Require(robot.Position.x>.7f&&robot.Position.x<.86f&&robot.Velocity.x<.01f,"Thrust must stop at station collision and remove inward velocity.");
            robot.SetPose(Vector2.zero,0); robot.RotateAbout(new Vector2(2,0),180);
            Require(robot.Position.x<.86f,"Grab-pivot rotation bypassed collision.");
            robot.SetPose(Vector2.zero,0); robot.HoldBack(new Vector2(3,0));
            Require(robot.Position.x<.86f,"Arm correction bypassed collision.");
            Object.DestroyImmediate(wall); robot.SetPose(home,roll);
        }

        private static object Fields(Component c)=>c.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public)
            .Where(f=>f.FieldType.IsPrimitive||f.FieldType.IsEnum||f.FieldType==typeof(string)||f.FieldType==typeof(Vector2)||f.FieldType==typeof(Vector3))
            .ToDictionary(f=>f.Name,f=>f.GetValue(c)?.ToString());
        private static string Snapshot(EvaLevel l)=>JsonConvert.SerializeObject(new{
            level=Fields(l),robot=Fields(l.robot),thrusters=Fields(l.thrusters),
            camera=new{position=l.viewCamera.transform.position.ToString("F6"),rotation=l.viewCamera.transform.rotation.ToString("F6"),l.viewCamera.nearClipPlane,l.viewCamera.farClipPlane},
            parts=l.All.Select(p=>new{values=Fields(p),position=p.transform.localPosition.ToString("F6"),rotation=p.transform.localRotation.ToString("F6"),
                scale=p.transform.localScale.ToString("F6"),parent=p.transform.parent.name}),
            colliders=Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c=>c.GetComponentInParent<EvaArtPresentation>()==null).Select(c=>new{c.name,type=c.GetType().Name,position=c.transform.position.ToString("F6")})
        });
        private static int Renderers(UnityEngine.SceneManagement.Scene scene)=>scene.GetRootGameObjects()
            .SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>(true)).Count(r=>r.enabled);
        private static void ValidateReferences(GameObject root)
        {
            foreach(var c in root.GetComponentsInChildren<Component>(true))
            {
                Require(c!=null,"Missing component."); var iterator=new SerializedObject(c).GetIterator();
                while(iterator.NextVisible(true))
                    if(iterator.propertyType==SerializedPropertyType.ObjectReference)
                        Require(iterator.objectReferenceValue!=null||iterator.objectReferenceInstanceIDValue==0,"Broken reference: "+c.name+" / "+iterator.propertyPath);
            }
        }
        internal static void Capture(Camera camera,string name)
        {
            var data=camera.GetUniversalAdditionalCameraData(); var aa=data.antialiasing;
            data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
            var previous=camera.targetTexture; var active=RenderTexture.active;
            var target=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32);
            camera.targetTexture=target; camera.Render(); camera.Render(); RenderTexture.active=target;
            var texture=new Texture2D(1600,900,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,1600,900),0,0); texture.Apply();
            Directory.CreateDirectory(Output); File.WriteAllBytes(Path.Combine(Output,name+".png"),texture.EncodeToPNG());
            camera.targetTexture=previous; RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(texture); data.antialiasing=aa;
        }

        public static void ValidatePlayMode()
        {
            EditorSceneManager.OpenScene(Level4EvaBuilder.ScenePath);
            Environment.SetEnvironmentVariable("SIGNALLOST_AUTOMATION","1");
            var terminal=Object.FindFirstObjectByType<SignalLost.Prototypes.PhoneTerminal.Terminal>();
            var serialized=new SerializedObject(terminal);
            serialized.FindProperty("port").intValue=18193;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SessionState.SetBool("L3Art.Play",true); SessionState.SetInt("L3Art.Phase",0);
            EditorApplication.EnterPlaymode();
        }
        private static double nextCheck;
        [InitializeOnLoadMethod]
        private static void RegisterPlayCheck()=>EditorApplication.update+=Tick;
        private static void Tick()
        {
            if(!SessionState.GetBool("L3Art.Play",false)||!EditorApplication.isPlaying||EditorApplication.timeSinceStartup<nextCheck) return;
            nextCheck=EditorApplication.timeSinceStartup+2;
            try
            {
                var level=Object.FindFirstObjectByType<EvaLevel>(); Require(level!=null,"No L3 level in Play.");
                var art=Object.FindFirstObjectByType<EvaArtPresentation>();
                var phase=SessionState.GetInt("L3Art.Phase",0);
                if(phase==0)
                {
                    level.SelectArmSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse);
                    level.robot.SetPose(Vector2.zero,0);
                    typeof(EvaLevel).GetMethod("Enter",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(level,new object[]{EvaLevel.Step.Knobs});
                    SessionState.SetInt("L3Art.Phase",1); return;
                }
                if(phase==1)
                {
                    Require(art.arm.gameObject.activeSelf==level.gripper.gameObject.activeSelf,"Arm visibility mismatch.");
                    Require(Quaternion.Angle(art.rotorA.localRotation,Quaternion.identity)>.01f,"Rotor animation did not start.");
                    ValidateStationCollision(art,level);
                    Capture(level.viewCamera,"07-play-hud");
                    foreach(var p in level.knobs) p.Complete(); level.cover.Complete();
                    typeof(EvaLevel).GetMethod("Enter",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(level,new object[]{EvaLevel.Step.Module});
                    SessionState.SetInt("L3Art.Phase",2); return;
                }
                if(phase==2)
                {
                    Capture(level.viewCamera,"08-play-module");
                    Require(art.Power01==0&&art.Extension01==0,"Reserve area must remain low-power before slider completion.");
                    level.Exhibition=true;
                    level.SkipStep();
                    Require(level.Current==EvaLevel.Step.Baffle&&!level.baffle.Done,"Exhibition must include manual reserve release.");
                    SessionState.SetInt("L3Art.Phase",3); return;
                }
                if(phase==3)
                {
                    Require(art.Power01==1&&art.Extension01==0,"Runtime power-on changed extraction state.");
                    Capture(level.viewCamera,"16-play-powered");
                    level.SkipStep();
                    Require(level.Current==EvaLevel.Step.Ring,"Baffle release did not advance to deployment.");
                    SessionState.SetInt("L3Art.Phase",4); nextCheck=EditorApplication.timeSinceStartup+3.5; return;
                }
                if(phase==4)
                {
                    Require(art.Extension01==1&&art.Deployment01==0,"Runtime antenna must extend while folded.");
                    Capture(level.viewCamera,"17-play-extracted");
                    level.ring.Advance(180); SessionState.SetInt("L3Art.Phase",5); return;
                }
                if(phase==5)
                {
                    Require(Mathf.Abs(art.Deployment01-.5f)<.01f,"Runtime ring drive is not proportional.");
                    Capture(level.viewCamera,"18-play-half-deployed");
                    level.SkipStep(); level.SkipStep();
                    Require(level.Current==EvaLevel.Step.Link,"Bayonet did not enter calibration.");
                    Require(!art.LinkReady&&level.Noise>.1f,"Image became clear before calibration.");
                    SessionState.SetInt("L3Art.Phase",6); nextCheck=EditorApplication.timeSinceStartup+6; return;
                }
                if(phase==6)
                {
                    Require(art.LinkReady&&level.Noise<.015f&&level.Current==EvaLevel.Step.Complete,"Link must acquire and clear image after calibration.");
                    Capture(level.viewCamera,"11-play-restored");
                    level.ResetLevel();
                    typeof(EvaArtPresentation).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(art,null);
                    Require(Quaternion.Angle(art.rotorA.localRotation,Quaternion.identity)<.01f,"Rotor did not reset.");
                    SessionState.SetInt("L3Art.Phase",7); return;
                }
                Require(level.All.All(p=>!p.Done&&Mathf.Abs(p.Progress)<.001f),"Whole-level reset left completed structures.");
                File.WriteAllText(Path.Combine(Output,"play-validation.json"),"{\"result\":\"PASS\",\"checks\":[\"Play initialization\",\"HUD captures\",\"arm visibility\",\"counter-rotation\",\"runtime swept station collisions\",\"reserve power extraction proportional deployment and calibration\",\"whole-level reset\"]}");
                SessionState.SetBool("L3Art.Play",false); EditorApplication.Exit(0);
            }
            catch(Exception e)
            {
                SessionState.SetBool("L3Art.Play",false); Debug.LogException(e);
                File.WriteAllText(Path.Combine(Output,"play-validation.json"),JsonConvert.SerializeObject(new{result="FAIL",error=e.ToString()}));
                EditorApplication.Exit(1);
            }
        }
    }
}
