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

namespace SignalLost.Prototypes.Level4Eva.Editor
{
    public static class EvaArtBuilder
    {
        public const string ArtName = "L3 · Communications Art";
        public const string Visuals = "P1 Visuals";
        private const string Root = Level4EvaBuilder.Root;
        private const string ArmRoot = "Assets/_Core/Art/FirstPersonArm";
        private sealed class Layout
        {
            public int version;
            public string units;
            public float rotor_rpm;
            public float camera_fov;
            public float reserve_travel_m,reserve_outreach_m,folded_angle;
            public float[][] petal_axes;
            public float[] rotor_local_axis;
            public StationContext station_context;
            public Dictionary<string,string> parents;
            public Dictionary<string,float[]> origins;
            public Instance[] instances;
        }
        private sealed class StationContext { public float[] position; public float yaw, scale; }
        private sealed class Instance { public string name, mesh, group, role, owner; public float[] position; public float roll; }

        [MenuItem("SignalLost/关卡 3/P1-1 升级舱外美术")]
        public static void Upgrade()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before upgrading L3 art.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(Level4EvaBuilder.ScenePath);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            var layout = JsonConvert.DeserializeObject<Layout>(File.ReadAllText(Root+"/Meshes/eva_layout.json"));
            if (layout?.version != 6 || layout.units != "metres" || layout.instances == null || layout.origins == null || layout.station_context == null)
                throw new InvalidDataException("Run build_eva.py first.");
            var kit = Import(Root+"/Meshes/SM_EvaKit.fbx");
            var armKit = Import(ArmRoot+"/Meshes/SM_FirstPersonArm.fbx");
            var materials = Materials();
            foreach (var i in layout.instances)
            {
                if (!kit.TryGetValue(i.mesh,out var source)) throw new InvalidDataException("Missing module: "+i.mesh);
                foreach (var m in source.sharedMaterials)
                    if (m == null || !materials.ContainsKey(m.name)) throw new InvalidDataException("Unmapped material: "+i.mesh+" / "+m?.name);
            }
            var level=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<EvaLevel>()).Single();
            var panel=level.cover.transform.parent;
            var parts=new Dictionary<string,EvaStructure>
            {
                ["Cover"]=level.cover,["Knob0"]=level.knobs[0],["Knob1"]=level.knobs[1],
                ["Module"]=level.module,["Baffle"]=level.baffle,["Ring"]=level.ring,
                ["Shaft"]=level.shaftSlide,["Collar"]=level.shaftTwist
            };
            // Remove only art from previous applications; gameplay objects never move.
            foreach (var t in panel.GetComponentsInChildren<Transform>(true).Where(t=>t.name==Visuals).ToArray())
                Object.DestroyImmediate(t.gameObject);
            foreach (var root in scene.GetRootGameObjects().Where(g=>g.name==ArtName)) Object.DestroyImmediate(root);
            var oldRig=level.viewCamera.transform.Find("EVA Shared Arm");
            if(oldRig!=null) Object.DestroyImmediate(oldRig.gameObject);
            foreach(var t in new[]{level.gripper,level.leftJaw,level.rightJaw})
            {
                var old=t.Find(Visuals);
                if(old!=null) Object.DestroyImmediate(old.gameObject);
            }
            foreach(var r in panel.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(r.GetComponent<TextMesh>()!=null)
                {
                    // New face plates sit slightly proud of the old whitebox surfaces.
                    var p=r.transform.localPosition; p.z=Mathf.Min(p.z,-.10f); r.transform.localPosition=p;
                    continue;
                }
                r.enabled=false;
            }
            foreach(var root in scene.GetRootGameObjects().Where(g=>g.name=="CommsArray"))
                foreach(var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled=false;
            foreach(var r in level.gripper.GetComponentsInChildren<MeshRenderer>(true)) r.enabled=false;
            level.armBeam.GetComponent<Renderer>().enabled=false;

            var art=new GameObject(ArtName).transform; SceneManager.MoveGameObjectToScene(art.gameObject,scene);
            var groups=new Dictionary<string,Transform>();
            foreach(var pair in parts) groups[pair.Key]=Group(pair.Value.transform);
            groups["Panel"]=Group(panel);
            groups["ModuleBody"]=Group(level.module.tilted);
            var stationContext=new GameObject("SL-1 Full Station").transform;
            stationContext.SetParent(art,false);
            stationContext.localRotation=Quaternion.Euler(0,layout.station_context.yaw,0);
            stationContext.localPosition=V(layout.station_context.position);
            stationContext.localScale=Vector3.one*layout.station_context.scale;
            foreach(var name in layout.origins.Keys.Where(n=>!groups.ContainsKey(n)))
            {
                groups[name]=new GameObject(name).transform;
                groups[name].SetParent(name is "StationWorld" or "RotorA" or "RotorB" ? stationContext : art,false);
                groups[name].localPosition=V(layout.origins[name]);
            }
            foreach(var pair in layout.parents) groups[pair.Key].SetParent(groups[pair.Value],false);
            var bindings=new List<(Instance item,MeshRenderer renderer)>();
            foreach(var i in layout.instances)
            {
                if(!groups.TryGetValue(i.group,out var parent)) throw new InvalidDataException("Unknown group: "+i.group);
                var r=InstantiateMesh(i.name,kit[i.mesh],parent,V(i.position),materials);
                r.transform.localRotation=Quaternion.Euler(0,0,i.roll);
                bindings.Add((i,r));
                if(i.group is "World" or "Panel") GameObjectUtility.SetStaticEditorFlags(r.gameObject,StaticEditorFlags.BatchingStatic);
            }
            Renderer[] Bound(string owner,string role)=>bindings.Where(b=>b.item.owner==owner&&b.item.role==role).Select(b=>(Renderer)b.renderer).ToArray();
            foreach(var pair in parts)
            {
                var p=pair.Value;
                p.gripRenderers=Bound(pair.Key,"grip"); p.highlightRenderers=Bound(pair.Key,"body");
                p.statusRenderers=Bound(pair.Key,"status"); p.progressRenderers=Bound(pair.Key,"progress");
            }
            // Sliding spindle and rotating collar intentionally share one grip.
            level.shaftSlide.gripRenderers=level.shaftTwist.gripRenderers;
            level.shaftSlide.highlightRenderers=level.shaftSlide.highlightRenderers.Concat(level.shaftTwist.highlightRenderers).ToArray();
            level.baffleHintRenderers=Bound("Baffle","hint");
            var presenter=art.gameObject.AddComponent<EvaArtPresentation>();
            presenter.level=level; presenter.rotorA=groups["RotorA"]; presenter.rotorB=groups["RotorB"]; presenter.rotorRpm=layout.rotor_rpm;
            presenter.rotorLocalAxis=V(layout.rotor_local_axis);
            presenter.antennaAssembly=groups["AntennaAssembly"];
            presenter.reflectorPetals=Enumerable.Range(0,layout.petal_axes.Length).Select(i=>groups["Petal"+i]).ToArray();
            presenter.petalAxes=layout.petal_axes.Select(V).ToArray(); presenter.reserveTravel=layout.reserve_travel_m; presenter.reserveOutreach=layout.reserve_outreach_m; presenter.foldedAngle=layout.folded_angle;
            presenter.feed=groups["Feed"]; presenter.mast=groups["Mast"]; presenter.boom=groups["Boom"]; presenter.hatchL=groups["HatchL"]; presenter.hatchR=groups["HatchR"];
            presenter.sectorLamps=Bound("Sector","sector"); presenter.linkLamps=Bound("Link","feedback");
            level.antennaPresentation=presenter;
            presenter.arm=BuildArm(level,armKit);
            var lights=new List<Light>();
            foreach(var p in new[]{new Vector3(-1.5f,1.45f,-.25f),new Vector3(1.5f,1.45f,-.25f),new Vector3(7,8,26),new Vector3(23,8,26)})
            {
                var go=new GameObject("Reserve Sector Worklight",typeof(Light)); go.transform.SetParent(art,false); go.transform.localPosition=p;
                var target=lights.Count<2?new Vector3(0,0,-.1f):new Vector3(15,18,28);
                go.transform.rotation=Quaternion.LookRotation(target-go.transform.position);
                var light=go.GetComponent<Light>(); light.type=LightType.Spot;
                light.color=new Color(.94f,.97f,1); light.range=lights.Count<2?12:65; light.spotAngle=75; light.innerSpotAngle=45;
                light.shadows=LightShadows.Soft; light.intensity=0; lights.Add(light);
            }
            presenter.sectorLights=lights.ToArray(); presenter.RefreshFeedback();
            foreach(var label in panel.GetComponentsInChildren<TextMesh>(true))
                if(label.text.Contains("COMMS ARRAY")||label.text.Contains("RESERVE ANTENNA")) label.text="SL-1   RESERVE ANTENNA   LOCAL";
            Label(art,"LOCAL POWER / RESERVE B",new Vector3(0,1.52f,.08f),.065f);
            Label(art,"MAIN A : FAULT   /   B : MANUAL RESERVE",new Vector3(0,-1.43f,.08f),.06f);
            // Concave mesh colliders preserve the ring apertures and truss gaps.
            // They are queried by the existing kinematic robot, with no rigidbody.
            foreach(var binding in bindings.Where(b=>b.item.group is "StationWorld" or "RotorA" or "RotorB" ||
                b.item.group=="World"&&b.item.role==""&&b.item.name.StartsWith("SM_EVA_") ||
                b.item.group.StartsWith("Petal") || b.item.group is "HatchL" or "HatchR" or "Mast" or "Boom" or "AntennaAssembly" or "Feed"))
            {
                var collider=binding.renderer.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh=binding.renderer.GetComponent<MeshFilter>().sharedMesh;
            }
            level.robot.stationCollisionRoot=art;
            level.viewCamera.fieldOfView=layout.camera_fov;
            Lighting(scene,level);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[L3 Art] Applied {layout.instances.Length} instances; pivots and interaction tuning preserved.");
        }

        private static void Label(Transform parent,string text,Vector3 position,float size)
        {
            var go=new GameObject("Label_"+text,typeof(TextMesh)); go.transform.SetParent(parent,false); go.transform.localPosition=position;
            var label=go.GetComponent<TextMesh>(); label.text=text; label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize=70; label.characterSize=size*.2f; label.anchor=TextAnchor.MiddleCenter;
            label.color=new Color(.76f,.83f,.84f); go.GetComponent<MeshRenderer>().sharedMaterial=label.font.material;
        }
        private static FirstPersonArmVisual BuildArm(EvaLevel level,Dictionary<string,MeshRenderer> kit)
        {
            var go=new GameObject("EVA Shared Arm",typeof(FirstPersonArmVisual));
            go.transform.SetParent(level.viewCamera.transform,false);
            var arm=go.GetComponent<FirstPersonArmVisual>();
            arm.anchor=level.shoulder.localPosition; arm.target=level.gripper; arm.wristOffset=new Vector3(0,0,-.39f);
            var map=new Dictionary<string,Transform>
            {
                ["Gripper"]=Group(level.gripper),["LeftJaw"]=Group(level.leftJaw),["RightJaw"]=Group(level.rightJaw)
            };
            foreach(var n in new[]{"Base","Elbow","UpperLink","Forearm"})
            {
                map[n]=new GameObject(n).transform; map[n].SetParent(go.transform,false);
            }
            var shared=new Dictionary<string,Material>();
            foreach(var n in new[]{"M_WarmWhite_Matte","M_LightGray_Matte","M_Silver_Brushed","M_SafetyOrange","M_Emissive_Cyan"})
                shared[n]=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Corridor/Materials/"+n+".mat");
            shared["M_Maintenance_Recess"]=AssetDatabase.LoadAssetAtPath<Material>(ArmRoot+"/M_Maintenance_Recess.mat");
            foreach(var n in map.Keys)
                InstantiateMesh("SM_Arm_"+n,kit["SM_Arm_"+n],map[n],Vector3.zero,shared);
            arm.leftFinger=level.leftJaw; arm.rightFinger=level.rightJaw;
            arm.baseJoint=map["Base"]; arm.elbow=map["Elbow"]; arm.upperLink=map["UpperLink"]; arm.forearm=map["Forearm"];
            arm.RefreshPose(); return arm;
        }
        private static MeshRenderer InstantiateMesh(string name,MeshRenderer source,Transform parent,Vector3 position,Dictionary<string,Material> mats)
        {
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer)); go.transform.SetParent(parent,false); go.transform.localPosition=position;
            go.GetComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
            var r=go.GetComponent<MeshRenderer>(); r.sharedMaterials=source.sharedMaterials.Select(m=>mats[m.name]).ToArray(); return r;
        }
        private static Transform Group(Transform parent)
        {
            if(parent==null) throw new InvalidDataException("Missing gameplay parent.");
            var t=new GameObject(Visuals).transform; t.SetParent(parent,false); return t;
        }
        private static Vector3 V(float[] v)=>new(v[0],v[1],v[2]);
        private static Dictionary<string,MeshRenderer> Import(string path)
        {
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=AssetImporter.GetAtPath(path) as ModelImporter ?? throw new FileNotFoundException(path);
            importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation=ModelImporterMaterialLocation.InPrefab;
            importer.importAnimation=importer.importCameras=importer.importLights=false;
            importer.importNormals=ModelImporterNormals.Import; importer.bakeAxisConversion=false; importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>()
                .ToDictionary(r=>r.GetComponent<MeshFilter>().sharedMesh.name,r=>r);
        }
        private static Dictionary<string,Material> Materials()
        {
            var result=new Dictionary<string,Material>();
            foreach(var entry in new[]{("White","#F0F0E9"), ("Gray","#D4D7D8"),("Steel","#92999D"),("Orange","#E77D35"),
                ("Recess","#343F44"),("Solar","#152A42"),("Cyan","#43BFC8")})
            {
                var name="M_EvaArt_"+entry.Item1; var path=Root+"/Materials/"+name+".mat";
                var m=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(m==null) { m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name}; AssetDatabase.CreateAsset(m,path); }
                ColorUtility.TryParseHtmlString(entry.Item2,out var color); m.SetColor("_BaseColor",color);
                m.SetFloat("_Metallic",entry.Item1=="Steel"?.3f:0); m.SetFloat("_Smoothness",.45f);
                if(entry.Item1=="Cyan") { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor",color*1.3f); m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive; }
                EditorUtility.SetDirty(m); result[name]=m;
            }
            foreach(var n in new[]{"M_Eva_Grip","M_Eva_Lamp","M_Eva_Hint"})
                result[n]=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/"+n+".mat") ?? throw new FileNotFoundException(n);
            return result;
        }
        private static void Lighting(Scene scene,EvaLevel level)
        {
            RenderSettings.ambientMode=AmbientMode.Flat; RenderSettings.ambientLight=new Color(.16f,.17f,.185f);
            RenderSettings.fog=false;
            var sun=scene.GetRootGameObjects().Single(g=>g.name=="Sun").GetComponent<Light>();
            sun.intensity=1.7f; sun.color=new Color(1f,.98f,.94f); sun.shadows=LightShadows.Soft;
            var helmet=level.viewCamera.GetComponentInChildren<Light>(); helmet.intensity=2.4f;
            var volume=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Volume>()).SingleOrDefault();
            if(volume!=null)
            {
                var path=Root+"/EvaVolume.asset"; var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
                if(profile==null)
                {
                    profile=Object.Instantiate(volume.sharedProfile); profile.name="EvaVolume";
                    // Clone profile components as subassets: no shared Corridor edits.
                    profile.components=volume.sharedProfile.components.Select(c=>Object.Instantiate(c)).ToList();
                    AssetDatabase.CreateAsset(profile,path);
                    foreach(var component in profile.components) AssetDatabase.AddObjectToAsset(component,profile);
                }
                if(profile.TryGet<Bloom>(out var bloom)) bloom.intensity.Override(.20f);
                volume.sharedProfile=profile; EditorUtility.SetDirty(profile);
            }
        }
    }
}
