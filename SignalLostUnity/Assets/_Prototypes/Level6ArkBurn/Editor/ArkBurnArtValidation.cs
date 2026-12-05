using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level6ArkBurn.Editor
{
    public static class ArkBurnArtValidation
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        private static string Output=>Path.GetFullPath("Logs/L4Art");
        private static void Check(bool condition,string message)
        { if(!condition)throw new InvalidOperationException("[L4 art] "+message); }
        private static string Snapshot(ArkBurnLevel level)
        {
            var v=level.GetComponent<ArkBurnVisuals>();
            return JsonConvert.SerializeObject(new {
                tuning=typeof(ArkBurnLevel).GetFields(BindingFlags.Instance|BindingFlags.Public)
                    .Where(f=>f.FieldType==typeof(float)||f.FieldType==typeof(Vector2)).ToDictionary(f=>f.Name,f=>
                        f.FieldType==typeof(Vector2)?(object)new[]{((Vector2)f.GetValue(level)).x,((Vector2)f.GetValue(level)).y}:f.GetValue(level)),
                grips=new[]{v.smallWheelPivot,v.crankHandle,v.heavyFlywheelPivot,v.safetyLatchHandle,v.redlinePinHandle,v.throttlePivot}
                    .Select(t=>new {t.name,position=V(t.localPosition),rotation=new[]{t.localRotation.x,t.localRotation.y,t.localRotation.z,t.localRotation.w},scale=V(t.localScale)}),
                lens=v.mainCamera.fieldOfView,
                shots=new[]{v.jettisonCameraPose,v.consoleCameraPose}.Select(t=>new{position=V(t.position),rotation=new[]{t.rotation.x,t.rotation.y,t.rotation.z,t.rotation.w}})
            },new JsonSerializerSettings{ReferenceLoopHandling=ReferenceLoopHandling.Ignore});
        }
        private static float[] V(Vector3 value)=>new[]{value.x,value.y,value.z};
        public static void UpgradeAndValidate()
        {
            try
            {
                Directory.CreateDirectory(Output);
                var scene=EditorSceneManager.OpenScene(Level6ArkBurnBuilder.ScenePath);
                var level=Object.FindFirstObjectByType<ArkBurnLevel>();
                level.visuals=level.GetComponent<ArkBurnVisuals>();
                var before=Snapshot(level);
                ArkBurnArtBuilder.Apply(scene);
                Check(before==Snapshot(level),"Art changed interaction transforms, shots, lens or gameplay tuning.");
                var count=scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<MeshRenderer>(true).Length);
                ArkBurnArtBuilder.Apply(scene);
                Check(count==scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<MeshRenderer>(true).Length),"Repeated upgrade duplicates geometry.");
                Check(before==Snapshot(level),"Second upgrade changed gameplay.");
                var v=level.visuals; var art=v.artPresentation;
                Check(art!=null&&art.arm!=null,"Art / shared arm missing.");
                foreach(var mesh in art.GetComponentsInChildren<MeshFilter>(true))
                {
                    Check(mesh.sharedMesh!=null,"Missing mesh "+mesh.name);
                    foreach(var mat in mesh.GetComponent<Renderer>().sharedMaterials)Check(mat!=null,"Missing material "+mesh.name);
                }
                var wheel=v.smallWheelPivot.GetComponentsInChildren<MeshFilter>(true).Single(f=>f.name=="SM_Burn_HandWheelBody").sharedMesh.bounds;
                Check(Mathf.Abs(wheel.size.x-.36f)<.02f && Mathf.Abs(wheel.size.y-.36f)<.02f && wheel.size.z<.08f,"FBX metre / axis conversion.");
                foreach(var rotor in new[]{art.bridgeRotorA,art.bridgeRotorB})
                {
                    var bounds=rotor.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                    Check(bounds.size.x>340&&bounds.size.y>340&&bounds.size.z<80,"Wrong ring plane / scale.");
                }
                var centres=new[]{art.bridgeRotorA.position,art.bridgeRotorB.position};
                Check(Mathf.Abs(Vector3.Distance(centres[0],centres[1])-55)<.01f,"Wrong ring spacing.");
                Check(v.jettisonTruss.parent==v.smallWheelPivot.parent.parent,"Pallet must outlive replaceable art and remain independent of spaceWorld.");
                Check(art.GetComponentsInChildren<Collider>(true).Length==0,"Presentation added interaction collision.");
                ValidateIntegratedCabin(v,art);
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var component in root.GetComponentsInChildren<Component>(true))
                    {
                        Check(component!=null,"Missing script.");
                        var iterator=new SerializedObject(component).GetIterator();
                        while(iterator.NextVisible(true))
                            if(iterator.propertyType==SerializedPropertyType.ObjectReference)
                                Check(iterator.objectReferenceValue!=null||iterator.objectReferenceInstanceIDValue==0,"Broken reference "+component.name+"."+iterator.propertyPath);
                    }
                ArkBurnValidation.ValidateCrank();
                EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                File.WriteAllText(Path.Combine(Output,"validation.json"),JsonConvert.SerializeObject(new{result="PASS",renderers=count,gameplayPreserved=true,idempotent=true,metres=true,ringSpacing=55},Formatting.Indented));
                Debug.Log("[L4 art] PASS: scene, gameplay preservation, repeat upgrade, metres, axes, ring planes, references.");
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
        private static void ValidateIntegratedCabin(ArkBurnVisuals v,ArkBurnArtPresentation art)
        {
            Check(art.commandRoot!=null&&art.endingCommandRoot!=null,"Missing shared pressure cabin.");
            var modules=art.commandRoot.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f=>f.name);
            var ending=art.endingCommandRoot.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f=>f.name);
            var manifest=JObject.Parse(File.ReadAllText(Level6ArkBurnBuilder.Root+"/Meshes/ark_layout.json"));
            foreach(var name in manifest["command_modules"].Values<string>())
            {
                Check(modules.ContainsKey(name)&&ending.ContainsKey(name),"Missing cabin module: "+name);
                Check(modules[name].sharedMesh==ending[name].sharedMesh,"Interior and ending use different cabin meshes: "+name);
                Check(Vector3.Distance(modules[name].transform.localPosition,Vector3.zero)<.0001f&&modules[name].transform.localScale==Vector3.one,"Cabin module must use shared physical origin.");
            }
            var glass=modules["SM_Burn_ObservationGlass"].sharedMesh.bounds;
            Check(glass.size.x>4.9f&&glass.size.y>1.65f,"Expected one continuous panorama pane.");
            var console=modules["SM_Burn_ConsoleChassis"].sharedMesh.bounds;
            Check(Mathf.Abs(console.max.z-(float)manifest["window_rear_z"])<.008f,"Console must physically meet window sill.");
            foreach(var binding in new[]{(v.safetyLatchRenderers,.23f,.08f),(v.redlinePinRenderers,.16f,.16f)})
            {
                var bounds=binding.Item1.Single().bounds;
                Check(bounds.size.x>binding.Item2&&bounds.size.y>binding.Item3,"Grip mesh inherited primitive sizing: "+binding.Item1.Single().name);
            }
            Check(v.consoleCameraPose.position.z+v.flightViewOffset.z>glass.max.z+.25f,"Flight camera must move beyond console and observation pane.");
        }
        public static void ValidatePlayMode()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(Level6ArkBurnBuilder.ScenePath);
            ArkBurnArtBuilder.Apply(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Directory.CreateDirectory(Output); SessionState.SetBool("L4ArtPlay",true);
            SessionState.SetInt("L4ArtStep",0); EditorApplication.update+=Poll; EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        private static void Resume(){if(SessionState.GetBool("L4ArtPlay",false))EditorApplication.update+=Poll;}
        private static void Poll()
        {
            if(!EditorApplication.isPlaying||EditorApplication.isCompiling||Time.frameCount<4)return;
            try
            {
                var level=Object.FindFirstObjectByType<ArkBurnLevel>(); var v=level.visuals; var art=v.artPresentation;
                var step=SessionState.GetInt("L4ArtStep",0);
                void Enter(ArkBurnLevel.Stage stage)=>typeof(ArkBurnLevel).GetMethod("EnterStage",Private).Invoke(level,new object[]{stage});
                void Tick()=>typeof(ArkBurnLevel).GetMethod("Update",Private).Invoke(level,null);
                void Capture(string name)=>ArkBurnValidationCapture(v.mainCamera,name);
                switch(step)
                {
                    case 0:
                        level.Restart();level.hud.SetCenterMessage(null);
                        level.SelectArmSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.KeyboardMouse);
                        Check(art.releaseSet.activeSelf&&!art.bridgeSet.activeSelf,"Restart did not select release set.");
                        Capture("01-release");
                        break;
                    case 1:
                        v.DetachTruss();var start=v.jettisonTruss.position;v.UpdateTruss(3);
                        Check(v.jettisonTruss.position.z>start.z+5,"Pallet did not separate outboard.");
                        Check(art.releaseDogs.All(t=>Quaternion.Angle(t.localRotation,Quaternion.identity)>60),"Release dogs did not retract.");
                        Capture("02-separated");
                        Enter(ArkBurnLevel.Stage.Slew);break;
                    case 2:
                        typeof(ArkBurnLevel).GetField("stageAge",Private).SetValue(level,1f);Tick();
                        v.SetFlightView(true,true);v.UpdateCameraRig(1);level.hud.SetCenterMessage(null);
                        Check(art.bridgeSet.activeSelf&&!art.releaseSet.activeSelf,"Slew did not select command set.");
                        Check(v.mainCamera.transform.position.z>.4f,"Flight shot did not clear console/window.");
                        var console=art.commandRoot.GetComponentsInChildren<Renderer>(true).Single(r=>r.name=="SM_Burn_ConsoleChassis");
                        Check(v.mainCamera.WorldToViewportPoint(console.bounds.center).z<0,"Console must be behind flight camera.");
                        Capture("03-slew");Enter(ArkBurnLevel.Stage.SafetyLatch);break;
                    case 3:
                        v.SetFlightView(false,true);v.UpdateCameraRig(1);
                        v.UpdateGripper(false,Vector3.zero,false);
                        v.SetSafetyLatch(0,true,false,false,false);
                        level.hud.SetScreenFx(0,0,0);Capture("09-main-switch");
                        var latchStart=v.safetyLatchHandle.position;
                        v.SetSafetyLatch(1,false,false,false,true);
                        Check(Mathf.Abs(latchStart.y-v.safetyLatchHandle.position.y-.34f)<.001f,"Switch stroke changed.");
                        level.hud.SetFlywheelHud(false,0,0);
                        Enter(ArkBurnLevel.Stage.RedlineOverride);
                        typeof(ArkBurnLevel).GetField("commandLever01",Private).SetValue(level,.6f);
                        v.SetFlightView(false,true);v.UpdateCameraRig(1);
                        v.SetSafetyLatch(1,true,false,false,true);v.SetThrottleLever(.6f,.6f,true,true,true,false);
                        // Capture the settled open position, not the first frame
                        // of the existing safety-cage animation.
                        for(var i=0;i<40;i++)v.SetSafetyLatch(1,true,false,false,true);
                        v.SetRedlinePin(0,true,true,false,false);level.hud.SetCenterMessage(null);
                        var pinBlock=new MaterialPropertyBlock();
                        foreach(var renderer in v.redlinePinRenderers)
                            for(var slot=0;slot<renderer.sharedMaterials.Length;slot++)
                            {
                                Check(renderer.sharedMaterials[slot].IsKeywordEnabled("_EMISSION"),"Pin material cannot emit: "+slot);
                                renderer.GetPropertyBlock(pinBlock,slot);
                                var emission=pinBlock.GetColor("_EmissionColor");
                                Check(emission.g>.001f&&emission.b>.001f,"Whole pin must emit, including shaft: "+slot);
                                Check(pinBlock.GetColor("_BaseColor")==renderer.sharedMaterials[slot].GetColor("_BaseColor"),"L1 grip treatment must preserve original finish.");
                            }
                        level.hud.SetThrottleHud(true,false,true,true,.6f,.6f,30,false,false,0,.46f);
                        Capture("04-limit-pin");
                        level.hud.SetGameplayVisible(false);level.hud.SetScreenFx(0,0,0);
                        art.arm.gameObject.SetActive(false);Capture("10-console-clean");
                        ValidateControlHighlights(v);
                        v.SetRedlinePin(0,true,false,true,false);Capture("15-pin-hover-L1");
                        v.SetRedlinePin(0,true,false,false,true);Capture("16-pin-held-L1");
                        v.SetRedlinePin(0,true,false,false,false);
                        ValidateArmClearance(v);
                        v.gripper.position=v.safetyLatchHandle.position;
                        v.UpdateGripper(true,v.safetyLatchHandle.position,true);art.arm.gameObject.SetActive(true);art.RefreshArmPose();
                        Capture("13-arm-main-switch");
                        v.gripper.position=v.redlinePinHandle.position;
                        v.UpdateGripper(true,v.redlinePinHandle.position,true);art.RefreshArmPose();
                        Capture("14-arm-safety-pin");
                        level.hud.SetGameplayVisible(true);break;
                    case 4:
                        Enter(ArkBurnLevel.Stage.ThrottleMaxQ);v.SetFlightView(true,true);v.UpdateCameraRig(1);
                        typeof(ArkBurnLevel).GetField("heavyLever01",Private).SetValue(level,1f);
                        typeof(ArkBurnLevel).GetField("commandLever01",Private).SetValue(level,1f);
                        v.SetRedlinePin(1,true,false,false,false);v.SetThrottleLever(1,1,true,true,true,true);
                        v.SetSafetyLatch(1,false,false,false,true);
                        level.hud.SetThrottleHud(true,false,true,false,1,1,18,false,true,0,.46f);
                        Capture("05-full-command");
                        Enter(ArkBurnLevel.Stage.EndingExterior);break;
                    case 5:
                        level.hud.SetGameplayVisible(false);
                        v.UpdateEndingShot(0);ArkBurnValidationCapture(v.endingCamera,"06-ending-near");
                        var observer=v.endingCamera.transform.position;
                        var earth=v.endingCamera.WorldToViewportPoint(v.endingEarth.position);
                        Check(earth.z>0&&earth.x>.05f&&earth.x<.95f&&earth.y>.05f&&earth.y<.95f,"Earth must frame the incoming station.");
                        var initialDistance=Vector3.Distance(observer,v.endingStation.position);
                        v.UpdateEndingShot(1.8f);ArkBurnValidationCapture(v.endingCamera,"17-ending-approach");
                        Check(Vector3.Distance(observer,v.endingStation.position)<initialDistance*.6f,"Station must approach camera first.");
                        v.UpdateEndingShot(2.8f);ArkBurnValidationCapture(v.endingCamera,"11-ending-ring-pass");
                        v.UpdateEndingShot(3.8f);ArkBurnValidationCapture(v.endingCamera,"12-ending-aft-pass");
                        v.UpdateEndingShot(7.5f);ArkBurnValidationCapture(v.endingCamera,"07-ending-wide");
                        Check(art.plumes.Length==4,"Expected four NTR plumes.");
                        Check(v.endingStation.localPosition.z>100,"Ship must recede into deep space.");
                        Check(Vector3.Distance(observer,v.endingCamera.transform.position)<.001f,"Observer must stay in place during the close pass.");
                        Check(v.endingCamera.WorldToViewportPoint(v.endingEarth.position).z<0,"Earth must leave frame after camera follows ship into space.");
                        var gap=new Vector2(ArkBurnEndingShot.Observer.x,ArkBurnEndingShot.Observer.y).magnitude-173*9.2f/660;
                        Check(gap>.25f&&gap<.65f,"Pass must be close without intersecting the rotor envelope.");
                        var ship=v.endingCamera.WorldToViewportPoint(v.endingStation.position);
                        Check(ship.z>0&&ship.x>.1f&&ship.x<.9f&&ship.y>.1f&&ship.y<.9f,"Tracking camera must retain departing ship in frame.");
                        CaptureFlybySequence(v);
                        foreach(var shaderName in new[]{"SignalLost/ArkEarth","SignalLost/ArkExhaust","SignalLost/ArkWindow"})
                            Check(!ShaderUtil.ShaderHasError(Shader.Find(shaderName)),"Shader compilation failed: "+shaderName);
                        v.SetEndingActive(false);v.SetJettisonShot(false);level.hud.SetGameplayVisible(false);level.hud.SetScreenFx(0,0,0);
                        v.UpdateGripper(false,Vector3.zero,false);
                        art.arm.gameObject.SetActive(false);
                        v.mainCamera.transform.position=new Vector3(10,5.5f,8);
                        v.mainCamera.transform.LookAt(new Vector3(0,1,-7));
                        Capture("08-integrated-cabin");
                        level.Restart();Tick();
                        Check(v.jettisonTruss.gameObject.activeSelf,"Restart did not restore pallet.");
                        Check(art.releaseDogs.All(t=>Quaternion.Angle(t.localRotation,Quaternion.identity)<.1f),"Restart did not reset separators.");
                        File.WriteAllText(Path.Combine(Output,"play-validation.json"),"{\"result\":\"PASS\",\"shots\":true,\"separation\":true,\"controls\":true,\"ending\":true,\"reset\":true}");
                        SessionState.SetBool("L4ArtPlay",false);EditorApplication.update-=Poll;EditorApplication.Exit(0);return;
                }
                SessionState.SetInt("L4ArtStep",step+1);
            }
            catch(Exception e)
            {
                Debug.LogException(e);File.WriteAllText(Path.Combine(Output,"play-validation.json"),JsonConvert.SerializeObject(new{result="FAIL",error=e.ToString()}));
                SessionState.SetBool("L4ArtPlay",false);EditorApplication.update-=Poll;EditorApplication.Exit(1);
            }
        }
        private static void ArkBurnValidationCapture(Camera camera,string name)
        {
            var method=typeof(ArkBurnValidation).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic);
            method.Invoke(null,new object[]{camera,"L4Art/"+name+".png"});
        }
        private static void ValidateControlHighlights(ArkBurnVisuals v)
        {
            var wave=.5f+.5f*Mathf.Sin(Time.unscaledTime*6.5f);
            var flash=.08f+.92f*wave*wave;
            var block=new MaterialPropertyBlock();
            foreach(var state in new[]{0,1,2,3})
            {
                v.SetSafetyLatch(0,state>0,state==2,state==3,false);
                v.SetRedlinePin(0,true,state>0,state==2,state==3);
                var glow=state==3?SignalLost.Prototypes.Level1Maintenance.MaintenanceHud.Grip*.95f:
                    state==2?SignalLost.Prototypes.Level1Maintenance.MaintenanceHud.Hover*.85f:
                    state==1?SignalLost.Prototypes.Level1Maintenance.MaintenanceHud.Cyan*(.85f*flash):Color.black;
                foreach(var renderer in v.safetyLatchRenderers.Concat(v.redlinePinRenderers))
                    for(var slot=0;slot<renderer.sharedMaterials.Length;slot++)
                    {
                        renderer.GetPropertyBlock(block,slot);var material=renderer.sharedMaterials[slot];
                        Check(block.GetColor("_BaseColor")==material.GetColor("_BaseColor"),"Original finish changed in L1 highlight state "+state);
                        var expected=material.GetColor("_EmissionColor")+glow;
                        var actual=block.GetColor("_EmissionColor");
                        Check(Vector4.Distance(actual,expected)<.001f,"L1 emission mismatch for slot "+slot+" state "+state);
                    }
            }
            v.SetSafetyLatch(1,false,false,false,true);v.SetRedlinePin(0,true,true,false,false);
        }
        private static void ValidateArmClearance(ArkBurnVisuals v)
        {
            var art=v.artPresentation;var min=float.PositiveInfinity;
            foreach(var x in new[]{-1.10f,0f,.30f,.62f,1.10f})
                foreach(var y in new[]{.72f,1.01f,1.35f,1.8f})
                {
                    v.gripper.position=new Vector3(x,y,-.74f);art.RefreshArmPose();
                    foreach(var mesh in art.arm.GetComponentsInChildren<MeshFilter>(true))
                        foreach(var vertex in mesh.sharedMesh.vertices)
                        {
                            var p=mesh.transform.TransformPoint(vertex);
                            if(Mathf.Abs(p.x)<1.28f&&p.z> -1.20f&&p.z<-.20f)
                            {
                                min=Mathf.Min(min,p.y);
                                Check(p.y>1.005f,"Arm penetrated console deck at "+p+" / "+mesh.name);
                            }
                        }
                }
            File.WriteAllText(Path.Combine(Output,"arm-clearance.json"),JsonConvert.SerializeObject(new{result="PASS",sampledPoses=20,minimumDeckVertexY=min,deckTop=.995f}));
        }
        private static void CaptureFlybySequence(ArkBurnVisuals visuals)
        {
            var folder=Path.Combine(Output,"FlybyFrames");Directory.CreateDirectory(folder);
            var camera=visuals.endingCamera;var previous=camera.targetTexture;var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(1280,720,24);var pixels=new Texture2D(1280,720,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=rt;
                for(var frame=0;frame<Mathf.CeilToInt(ArkBurnEndingShot.Duration*15);frame++)
                {
                    visuals.UpdateEndingShot(frame/15f);camera.Render();RenderTexture.active=rt;
                    pixels.ReadPixels(new Rect(0,0,1280,720),0,0);pixels.Apply();
                    File.WriteAllBytes(Path.Combine(folder,$"{frame:000}.png"),pixels.EncodeToPNG());
                }
            }
            finally{camera.targetTexture=previous;RenderTexture.active=active;Object.DestroyImmediate(pixels);RenderTexture.ReleaseTemporary(rt);}
        }
    }
}
