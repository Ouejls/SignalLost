using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using SignalLost.Core.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SignalLost.Prototypes.Level6ArkBurn.Editor
{
    public static class ArkBurnArtBuilder
    {
        public const string ArtName = "L4 · Release & Burn Art";
        private const string VisualName = "P1 Visuals";
        private const string Root = Level6ArkBurnBuilder.Root;
        private const string Corridor = "Assets/_Prototypes/Corridor/Materials/";
        private const string ArmRoot = "Assets/_Core/Art/FirstPersonArm";
        private sealed class Layout { public int version; public string units, source_hash; public Instance[] instances; public Finish[] materials; }
        private sealed class Instance { public string mesh, group; }
        private sealed class Finish { public string name,color; public float metallic,emission; }

        [MenuItem("SignalLost/终局关（方舟转向与点火）/P1-1 升级终局美术")]
        public static void Upgrade()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before replacing art.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene=EditorSceneManager.OpenScene(Level6ArkBurnBuilder.ScenePath);
            Apply(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            var layout=JsonConvert.DeserializeObject<Layout>(File.ReadAllText(Root+"/Meshes/ark_layout.json"));
            if (layout?.version!=2 || layout.units!="metres") throw new InvalidDataException("Run build_ark.py first.");
            var kit=Import(Root+"/Meshes/SM_ArkBurnKit.fbx");
            var materials=Materials(layout.materials);
            foreach (var item in layout.instances)
            {
                if(!kit.ContainsKey(item.mesh)) throw new InvalidDataException("Missing mesh "+item.mesh);
                if(kit[item.mesh].sharedMaterials.Any(m=>m==null||!materials.ContainsKey(m.name))) throw new InvalidDataException("Unmapped finish "+item.mesh);
            }
            var v=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<ArkBurnVisuals>(true)).Single();
            // Flight shots use a forward optical viewpoint beyond the console
            // and observation pane; hand interactions still return to the desk.
            v.flightViewOffset=new Vector3(0,.22f,2.85f);
            // Idempotent replacement of art-owned nodes only.
            foreach(var root in scene.GetRootGameObjects().Where(g=>g.name==ArtName).ToArray()) Object.DestroyImmediate(root);
            foreach(var t in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true))
                .Where(t=>t.name==VisualName||t.name=="L4 Shared Arm").ToArray())
                if(t!=null) Object.DestroyImmediate(t.gameObject);
            foreach(var name in new[]{"BridgeCabin","ExteriorStationProw","JettisonJunctionBay","MainIgnitionConsole"})
            {
                var root=scene.GetRootGameObjects().SingleOrDefault(g=>g.name==name);
                if(root!=null) foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true)) r.enabled=false;
            }
            foreach(var r in v.jettisonTruss.GetComponentsInChildren<Renderer>(true)) r.enabled=false;
            foreach(var r in v.endingStation.GetComponentsInChildren<Renderer>(true)) r.enabled=false;
            foreach(var r in v.gripper.GetComponentsInChildren<Renderer>(true)) r.enabled=false;
            v.armBeam.GetComponent<Renderer>().enabled=false;
            // Retain the established, independently animated tutorial geometry.
            foreach(var t in new[]{v.crankGhostRoot,v.throttleCommandPivot,v.throttleGhostPivot,v.detentSlotRoot})
                foreach(var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled=true;
            foreach(var r in v.arcSegmentRenderers) r.enabled=true;

            var art=new GameObject(ArtName); SceneManager.MoveGameObjectToScene(art,scene);
            var presenter=art.AddComponent<ArkBurnArtPresentation>(); presenter.visuals=v; v.artPresentation=presenter;
            presenter.controlHighlight=art.AddComponent<ArkBurnControlHighlight>();
            var bridge=Node("FX-CMD · Fixed command vault",art.transform,Vector3.zero);
            var bay=Node("FX-REL · Local release service alcove",art.transform,new Vector3(12,0,0));
            presenter.bridgeSet=bridge.gameObject; presenter.releaseSet=bay.gameObject;
            presenter.releaseGameplay=v.smallWheelPivot.parent.parent.gameObject;
            var map=new Dictionary<string,Transform>
            {
                ["Bridge"]=bridge,["Bay"]=bay,["FlywheelMount"]=Group(v.smallWheelPivot.parent),
                ["SmallWheel"]=Group(v.smallWheelPivot),["HeavyWheel"]=Group(v.heavyFlywheelPivot),
                ["CrankHandle"]=GripGroup(v.crankHandle,true),["Throttle"]=Group(v.throttlePivot),
                ["Latch"]=GripGroup(v.safetyLatchHandle),["Pin"]=GripGroup(v.redlinePinHandle),
                ["Hood"]=Group(v.safetyHoodPivot),["ThrottleBase"]=Group(v.throttlePivot.parent)
            };
            var bound=new Dictionary<string,Renderer>();
            foreach(var item in layout.instances.Where(i=>map.ContainsKey(i.group)))
                bound[item.group]=Mesh(item.mesh,kit[item.mesh],map[item.group],materials);
            // Preserve original grip targets but route highlight to finish-specific meshes.
            v.smallWheelHighlightRenderers=new[]{bound["SmallWheel"],bound["CrankHandle"]};
            v.heavyFlywheelRenderers=new[]{bound["HeavyWheel"]};
            v.throttleHandleRenderers=new[]{bound["Throttle"]};
            v.safetyLatchRenderers=new[]{bound["Latch"]}; v.redlinePinRenderers=new[]{bound["Pin"]};
            // Every pin slot must use an emission-capable material. Shared steel
            // did not have _EMISSION enabled, leaving only fragments highlighted.
            foreach(var r in v.redlinePinRenderers)
                r.sharedMaterials=r.sharedMaterials.Select(source=>
                {
                    var path=Root+"/Materials/M_Burn_Pin_"+source.name+".mat";
                    var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                    if(mat==null){mat=new Material(source){name="M_Burn_Pin_"+source.name};AssetDatabase.CreateAsset(mat,path);}
                    mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",Color.white*.001f);
                    mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    EditorUtility.SetDirty(mat);return mat;
                }).ToArray();

            var station=Station("SL-1 · Integrated command cabin",bridge,kit,materials,layout);
            presenter.commandRoot=station[2];
            presenter.bridgeRotorA=station[0]; presenter.bridgeRotorB=station[1];
            var releaseStation=Node("SL-1 · Release context",bay,new Vector3(0,1.48f,0));
            // Map station +X to screen left, -Y to forward. Same metres and relative positions.
            releaseStation.localRotation=Quaternion.Euler(0,-90,0);
            // -R * command-relative release point (17,-12,-44).
            releaseStation.localPosition+=new Vector3(-44,12,-17);
            var rs=Station("Station",releaseStation,kit,materials,layout);
            presenter.releaseRotorA=rs[0]; presenter.releaseRotorB=rs[1];
            // Real construction pallet, separate from the fixed saddle and continuous spine.
            // Gameplay transform must outlive the replaceable art root on repeated upgrades.
            v.jettisonTruss.SetParent(v.smallWheelPivot.parent.parent,false);
            v.jettisonTruss.localPosition=new Vector3(0,1.48f,0);
            v.jettisonTruss.localRotation=Quaternion.Euler(0,-90,0);
            v.jettisonTruss.localScale=Vector3.one;
            Mesh("Construction pallet",kit["SM_Burn_StationPallet"],Group(v.jettisonTruss),materials);
            presenter.releaseDogs=Enumerable.Range(0,2).Select(i=>
            {
                var dog=Node("Spring separator dog "+i,bay,new Vector3(i==0?-1.8f:1.8f,.58f,3.9f));
                Primitive(PrimitiveType.Cube,dog,new Vector3(0,0,.25f),new Vector3(.20f,.20f,.7f),materials["M_Burn_Steel"]);
                return dog;
            }).ToArray();
            presenter.releaseLamps=Enumerable.Range(0,2).Select(i=>Primitive(PrimitiveType.Cube,bay,new Vector3(i==0?-.95f:.95f,1.55f,.32f),new Vector3(.10f,.06f,.025f),materials["M_Burn_Cyan"])).ToArray();
            BuildEnding(v,presenter,kit,materials,layout);
            Earth(v);
            presenter.arm=BuildArm(v);
            presenter.RefreshArmPose();
            Lighting(bridge,bay,v);
            Labels(bridge,bay,v);
            foreach(var t in v.endingRoot.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
            v.endingCamera.cullingMask=1<<30;v.mainCamera.cullingMask&=~(1<<30);
            presenter.ResetPresentation(); presenter.SetShot(false);
            EditorUtility.SetDirty(v); EditorSceneManager.MarkSceneDirty(scene);
        }

        private static void Earth(ArkBurnVisuals v)
        {
            var path=Root+"/Materials/M_Burn_Earth.mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(mat==null){mat=new Material(Shader.Find("SignalLost/ArkEarth")){name="M_Burn_Earth"};AssetDatabase.CreateAsset(mat,path);}
            mat.shader=Shader.Find("SignalLost/ArkEarth");mat.SetFloat("_Damage",.7f);
            v.earthSurfaceRenderer=v.earthTransform.Find("EarthGlobe").GetComponent<Renderer>();
            v.earthSurfaceRenderer.sharedMaterial=mat;v.earthScarRenderer.enabled=false;
            v.endingEarth.Find("EarthBody").GetComponent<Renderer>().sharedMaterial=mat;
            v.endingEarth.Find("EarthFracture").GetComponent<Renderer>().enabled=false;
            EditorUtility.SetDirty(mat);
        }

        private static Transform[] Station(string name,Transform parent,Dictionary<string,MeshRenderer> kit,Dictionary<string,Material> mats,Layout layout)
        {
            var root=Node(name,parent,Vector3.zero);
            Mesh("Continuous fixed spine",kit["SM_Burn_StationFixed"],root,mats);
            var a=Node("Rotor A",root,new Vector3(0,0,-222)); var b=Node("Rotor B",root,new Vector3(0,0,-167));
            Mesh("Ring A",kit["SM_Burn_RotorA"],a,mats); Mesh("Ring B",kit["SM_Burn_RotorB"],b,mats);
            // These exact meshes are also the station concept's pressure cabin.
            // Both sides of the shell are rendered at a single physical location.
            var command=Node("Command pressure cabin · shared inside and outside",root,Vector3.zero);
            foreach(var item in layout.instances.Where(i=>i.group=="Command")) Mesh(item.mesh,kit[item.mesh],command,mats);
            return new[]{a,b,command};
        }

        private static void BuildEnding(ArkBurnVisuals v,ArkBurnArtPresentation p,Dictionary<string,MeshRenderer> kit,Dictionary<string,Material> mats,Layout layout)
        {
            var root=Group(v.endingStation);
            // Presentation scale keeps the close-pass camera clear of the rotor.
            const float shotScale=9.2f/660f;
            root.localScale=Vector3.one*shotScale;root.localPosition=new Vector3(0,0,297*shotScale);
            var rotors=Station("SL-1 · Full-scale departure",root,kit,mats,layout);
            p.endingCommandRoot=rotors[2];
            p.endingRotorA=rotors[0]; p.endingRotorB=rotors[1];
            v.endingStation.localPosition=ArkBurnEndingShot.StationPosition(0); v.endingStation.localRotation=Quaternion.identity;
            v.endingStation.localScale=Vector3.one;
            // Four independent exhausts, -X in station coordinates -> -Z here.
            var plumeRoot=Node("Four NTR exhausts",root,Vector3.zero); v.endingPlume=plumeRoot;
            var plumeMat=new Material(Shader.Find("SignalLost/ArkExhaust")){name="M_Burn_Plume"};
            var path=Root+"/Materials/M_Burn_Plume.mat";
            var stored=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(stored==null){AssetDatabase.CreateAsset(plumeMat,path);stored=plumeMat;}else Object.DestroyImmediate(plumeMat);
            stored.shader=Shader.Find("SignalLost/ArkExhaust");stored.color=new Color(.28f,.50f,.85f); p.plumes=new Transform[4];
            var k=0;
            foreach(var x in new[]{-11f,11f}) foreach(var y in new[]{-11f,11f})
            {
                var t=Node("Hydrogen exhaust "+k,plumeRoot,new Vector3(x,y,-627));
                var filter=t.gameObject.AddComponent<MeshFilter>();
                filter.sharedMesh=ExhaustMesh();t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=stored;
                p.plumes[k++]=t;
            }
            v.endingCamera.farClipPlane=18000; v.endingCamera.nearClipPlane=.035f;
            v.endingCamera.fieldOfView=48;
            v.endingCamera.transform.localPosition=ArkBurnEndingShot.Observer;
            v.endingCamera.transform.LookAt(v.endingStation.position+ArkBurnEndingShot.FocusOffset(0));
            v.endingEarth.localPosition=new Vector3(11,-8,-100);
            v.endingEarth.localScale=Vector3.one;
            // A restrained front fill keeps the incoming silhouette readable
            // against Earth without changing illumination in the playable room.
            var fill=Node("Arrival hull fill",Group(v.endingRoot.transform),Vector3.zero);
            fill.localRotation=Quaternion.Euler(18,180,0);
            var light=fill.gameObject.AddComponent<Light>();light.type=LightType.Directional;
            light.intensity=.65f;light.color=new Color(.91f,.95f,1f);
            light.shadows=LightShadows.None;light.cullingMask=1<<30;
            EndingStars(v.endingRoot.transform);
        }

        private static void EndingStars(Transform parent)
        {
            var root=Node("Distant stars",Group(parent),Vector3.zero);
            var path=Root+"/Meshes/SM_EndingStars.asset";var mesh=AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(path);
            if(mesh==null)
            {
                mesh=new UnityEngine.Mesh{name="SM_EndingStars"};
                var vertices=new List<Vector3>();var indices=new List<int>();var rng=new System.Random(611);
                for(var i=0;i<650;i++)
                {
                    var direction=new Vector3((float)rng.NextDouble()*2-1,(float)rng.NextDouble()*2-1,(float)rng.NextDouble()*2-1).normalized;
                    var position=direction*6000;var right=Vector3.Cross(direction,Vector3.up).normalized;
                    var up=Vector3.Cross(direction,right);var size=1.1f+(float)rng.NextDouble()*2.2f;
                    var n=vertices.Count;vertices.Add(position-right*size-up*size);vertices.Add(position+right*size-up*size);vertices.Add(position+up*size);
                    indices.AddRange(new[]{n,n+2,n+1,n,n+1,n+2});
                }
                mesh.SetVertices(vertices);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);
            }
            root.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var matPath=Root+"/Materials/M_Burn_Stars.mat";var material=AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if(material==null){material=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name="M_Burn_Stars"};AssetDatabase.CreateAsset(material,matPath);}
            material.color=new Color(.40f,.48f,.55f);root.gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;
        }

        private static UnityEngine.Mesh ExhaustMesh()
        {
            var path=Root+"/Meshes/SM_Exhaust.asset";var mesh=AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(path);
            if(mesh!=null)return mesh;
            mesh=new UnityEngine.Mesh{name="SM_Exhaust"};
            var vertices=new List<Vector3>();var uvs=new List<Vector2>();var triangles=new List<int>();
            var distances=new[]{0f,5,15,30,55,85,125};var radii=new[]{6.7f,7.3f,8.4f,10,13,16,20};
            const int n=48;
            for(var row=0;row<distances.Length;row++)for(var i=0;i<=n;i++)
            {
                var a=i*Mathf.PI*2/n;vertices.Add(new Vector3(Mathf.Cos(a)*radii[row],Mathf.Sin(a)*radii[row],-distances[row]));
                uvs.Add(new Vector2((float)i/n,distances[row]/125));
                if(row==0||i==n)continue;
                var k=row*(n+1)+i;triangles.AddRange(new[]{k,k+1,k-n-1,k+1,k-n,k-n-1});
            }
            mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,path);return mesh;
        }

        private static FirstPersonArmVisual BuildArm(ArkBurnVisuals v)
        {
            var kit=Import(ArmRoot+"/Meshes/SM_FirstPersonArm.fbx");
            var mats=new Dictionary<string,Material>();
            foreach(var name in new[]{"M_WarmWhite_Matte","M_LightGray_Matte","M_Silver_Brushed","M_SafetyOrange","M_Emissive_Cyan"})
                mats[name]=AssetDatabase.LoadAssetAtPath<Material>(Corridor+name+".mat");
            mats["M_Maintenance_Recess"]=AssetDatabase.LoadAssetAtPath<Material>(ArmRoot+"/M_Maintenance_Recess.mat");
            var go=Node("L4 Shared Arm",v.mainCamera.transform,Vector3.zero).gameObject;
            var arm=go.AddComponent<FirstPersonArmVisual>();arm.enabled=false;
            arm.target=Node("Visual wrist · console clearance",go.transform,Vector3.zero);
            var jawL=Node("Visual left finger",arm.target,Vector3.zero);var jawR=Node("Visual right finger",arm.target,Vector3.zero);
            var map=new Dictionary<string,Transform>{{"Gripper",arm.target},{"LeftJaw",jawL},{"RightJaw",jawR}};
            foreach(var n in new[]{"Base","Elbow","UpperLink","Forearm"})map[n]=Node(n,go.transform,Vector3.zero);
            foreach(var n in map.Keys)Mesh(n,kit["SM_Arm_"+n],map[n],mats);
            arm.baseJoint=map["Base"]; arm.elbow=map["Elbow"]; arm.upperLink=map["UpperLink"]; arm.forearm=map["Forearm"];
            arm.leftFinger=jawL;arm.rightFinger=jawR;return arm;
        }

        private static void Lighting(Transform bridge,Transform bay,ArkBurnVisuals v)
        {
            RenderSettings.ambientLight=new Color(.19f,.20f,.215f); RenderSettings.fog=false;
            foreach(var set in new[]{bridge,bay}) foreach(var x in new[]{-1.8f,1.8f})
            {
                var t=Node("Recessed service downlight",set,new Vector3(x,2.70f,-1.3f));
                t.rotation=Quaternion.Euler(68,0,0);
                var light=t.gameObject.AddComponent<Light>(); light.type=LightType.Spot; light.range=9;
                light.spotAngle=115; light.innerSpotAngle=42; light.intensity=5.5f;
                light.color=new Color(1,.97f,.91f); light.shadows=LightShadows.Soft;
            }
            v.mainCamera.farClipPlane=1800;
            var volume=Object.FindFirstObjectByType<Volume>();
            if(volume!=null && volume.sharedProfile!=null)
            {
                var path=Root+"/ArkBurnVolume.asset"; var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
                if(profile==null)
                {
                    profile=Object.Instantiate(volume.sharedProfile); profile.name="ArkBurnVolume";
                    profile.components=profile.components.Select(c=>Object.Instantiate(c)).ToList();
                    AssetDatabase.CreateAsset(profile,path); foreach(var c in profile.components)AssetDatabase.AddObjectToAsset(c,profile);
                }
                if(profile.TryGet<Bloom>(out var bloom))bloom.intensity.Override(.18f);
                volume.sharedProfile=profile; EditorUtility.SetDirty(profile);
            }
        }

        private static void Labels(Transform bridge,Transform bay,ArkBurnVisuals v)
        {
            Label("SL-1 / FX-CMD     FLIGHT CONTROL",bridge,new Vector3(0,2.95f,-.225f),.065f);
            Label("THRUST COMMAND / REMOTE ACTUATION",bridge,new Vector3(0,.77f,-1.19f),.045f);
            Label("01   MAIN DISCONNECT",bridge,new Vector3(.64f,1.53f,-.66f),.027f);
            Label("60% / STRUCTURAL HOLD",bridge,new Vector3(.63f,1.12f,-.86f),.032f);
            Label("SL-1 / FX-REL     CONSTRUCTION PALLET",bay,new Vector3(0,2.65f,.42f),.075f);
            Label("ISOLATED SERVICES  /  SPRING SEPARATORS ARMED",bay,new Vector3(0,.32f,-.77f),.043f);
            Label("GEARED ACCUMULATOR / CENTRIFUGAL RELEASE",bay,new Vector3(0,.86f,-.78f),.032f);
            Label("MISSION TIME COMPRESSED / ATTITUDE CONTROL",bridge,new Vector3(0,2.86f,-.225f),.025f);
        }
        private static void Label(string text,Transform parent,Vector3 pos,float size)
        {
            var t=Node(text,parent,pos); var label=t.gameObject.AddComponent<TextMesh>(); label.text=text;
            label.fontSize=64; label.characterSize=size*.08f; label.anchor=TextAnchor.MiddleCenter;
            label.color=new Color(.18f,.26f,.29f);
        }
        private static Dictionary<string,Material> Materials(Finish[] finishes)
        {
            var shared=new Dictionary<string,string>{{"White","M_WarmWhite_Matte"},{"Gray","M_LightGray_Matte"},{"Steel","M_Silver_Brushed"},{"Orange","M_SafetyOrange"},{"Cyan","M_Emissive_Cyan"}};
            return finishes.ToDictionary(f=>f.name,f=>
            {
                var key=f.name.Replace("M_Burn_","");
                if(key=="Glass")
                {
                    var glassPath=Root+"/Materials/M_Burn_Glass.mat";
                    var glass=AssetDatabase.LoadAssetAtPath<Material>(glassPath);
                    if(glass==null){glass=new Material(Shader.Find("SignalLost/ArkWindow")){name="M_Burn_Glass"};AssetDatabase.CreateAsset(glass,glassPath);}
                    glass.shader=Shader.Find("SignalLost/ArkWindow");return glass;
                }
                if(shared.TryGetValue(key,out var name))
                {
                    var existing=AssetDatabase.LoadAssetAtPath<Material>(Corridor+name+".mat");
                    if(existing==null)throw new FileNotFoundException(name); return existing;
                }
                var path=Root+"/Materials/"+f.name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(m==null){m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=f.name};AssetDatabase.CreateAsset(m,path);}
                ColorUtility.TryParseHtmlString(f.color,out var color);m.SetColor("_BaseColor",color);
                m.SetFloat("_Metallic",f.metallic);m.SetFloat("_Smoothness",.48f);
                // Interaction renderers receive emission via a property block.
                m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*f.emission);
                EditorUtility.SetDirty(m);return m;
            });
        }
        private static Dictionary<string,MeshRenderer> Import(string path)
        {
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var imp=AssetImporter.GetAtPath(path) as ModelImporter ?? throw new FileNotFoundException(path);
            imp.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;imp.materialLocation=ModelImporterMaterialLocation.InPrefab;
            imp.importAnimation=imp.importCameras=imp.importLights=false;imp.importNormals=ModelImporterNormals.Import;imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>().ToDictionary(r=>r.GetComponent<MeshFilter>().sharedMesh.name,r=>r);
        }
        private static Transform Group(Transform parent)=>Node(VisualName,parent,Vector3.zero);
        private static Transform GripGroup(Transform parent,bool cancelRotation=false)
        {
            var t=Group(parent);
            // Primitive handles encode dimensions in localScale. Exported meshes
            // already use metres; keep the grip transform but remove that sizing.
            var inverse=Matrix4x4.TRS(Vector3.zero,cancelRotation?parent.localRotation:Quaternion.identity,parent.localScale).inverse;
            t.localRotation=inverse.rotation;t.localScale=inverse.lossyScale;return t;
        }
        private static Transform Node(string name,Transform parent,Vector3 pos)
        {
            var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=pos;return t;
        }
        private static MeshRenderer Mesh(string name,MeshRenderer source,Transform parent,Dictionary<string,Material> mats)
        {
            var t=Node(name,parent,Vector3.zero);t.gameObject.AddComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterials=source.sharedMaterials.Select(m=>mats[m.name]).ToArray();return r;
        }
        private static Renderer Primitive(PrimitiveType type,Transform parent,Vector3 pos,Vector3 scale,Material mat)
        {
            var go=GameObject.CreatePrimitive(type);Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=scale;
            var r=go.GetComponent<Renderer>();r.sharedMaterial=mat;return r;
        }
    }
}
