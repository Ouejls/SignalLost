using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.Level4Eva;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SignalLost.Prototypes.Level4Docking.Editor
{
    public static class DockingSceneBuilder
    {
        public const string ScenePath = "Assets/_Prototypes/Level4Docking/Level4Docking.unity";
        private const string Materials = "Assets/_Prototypes/Corridor/Materials/M_";
        private static Material steel, dark, white, cyan, orange, glow;

        [MenuItem("SignalLost/关卡 4 白模/生成手动对接场景")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            steel = Mat("Silver_Brushed"); white = Mat("Ext_White"); dark = Mat("Ext_Steel");
            cyan = Mat("Emissive_Cyan"); orange = Mat("Emissive_Orange"); glow = Mat("Emissive_White");
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.37f,.43f,.48f);
            var sun = new GameObject("Observation window light", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(.83f,.93f,1f);
            sun.intensity = 1.8f;
            sun.transform.rotation = Quaternion.Euler(36,-32,0);
            var level = new GameObject("Manual docking", typeof(DockingControls), typeof(ArmInputRouter),
                typeof(ShaftSounds), typeof(EvaSounds), typeof(DockingHud), typeof(DockingLevel)).GetComponent<DockingLevel>();
            level.controls = level.GetComponent<DockingControls>();
            level.arm = level.GetComponent<ArmInputRouter>();
            level.hud = level.GetComponent<DockingHud>();
            level.mainView = CameraAt("Observation window", -8f, 58);
            level.mainView.tag = "MainCamera";
            level.mainView.gameObject.AddComponent<AudioListener>();
            level.portView = CameraAt("Docking camera", -8f, 39);
            level.portView.cullingMask = 1 << 8;
            level.portView.enabled = false; // The HUD installs its render target before enabling the feed.
            var net = new GameObject("SignalLostSession", typeof(Terminal), typeof(TerminalOverlay), typeof(HandTransport));
            Flag(net.GetComponent<Terminal>(), "enableHandEndpoint", true);
            Flag(net.GetComponent<TerminalOverlay>(), "visible", false);
            Flag(net.GetComponent<HandTransport>(), "debugOverlay", false);
            Exterior(level);
            Interior(level);
            level.interior.SetActive(false);
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != ScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[L4] Saved " + ScenePath);
        }
        private static void Exterior(DockingLevel l)
        {
            l.exterior = new GameObject("Observation bay");
            var root = l.exterior.transform;
            l.ring = Group("Station docking collar", root);
            Rim(l.ring, 3.06f, .28f, .48f, 32, steel);
            Rim(l.ring, 2.82f, .045f, .51f, 40, cyan);
            for (int i = 0; i < 24; i++)
                Radial(l.ring, i * 15f, 3.24f, new Vector3(.055f,i%3==0 ? .34f : .16f,.12f), -.3f, white);
            Radial(l.ring, 0, 2.66f, new Vector3(.19f,.58f,.29f), -.38f, cyan);
            l.shipIndex = Group("Cargo phase repeater", root);
            Radial(l.shipIndex, 0, 3.43f, new Vector3(.14f,.48f,.16f), -.3f, orange);
            for (int i = 0; i < 8; i++)
                Radial(root, i*45f+22.5f, 5.45f, new Vector3(.19f,4.2f,.34f), .5f, dark);

            l.ship = Group("Uncrewed supply vessel", root);
            Disc("Pressure hull", l.ship, Vector3.forward * .85f, 3.05f, 1.8f, white);
            Disc("Docking face", l.ship, Vector3.zero, 2.72f, .3f, dark);
            Rim(l.ship, 1.2f,.13f,.4f,16,steel);
            Radial(l.ship, 0f, 1.15f, new Vector3(.23f,.62f,.25f), -.25f, orange);
            for (int i = 0; i < 4; i++)
            {
                Radial(l.ship,i*90+45,1.65f,new Vector3(.46f,.74f,1.7f), .55f, dark);
                Radial(l.ship,i*90+45,1.88f,new Vector3(.22f,.12f,.18f), -.37f, cyan);
            }
            l.plume = Block("Misfiring thruster", l.ship, new Vector3(1.82f,1.82f,.85f), new Vector3(.3f,1.4f,.32f), orange).gameObject;
            l.plume.transform.localRotation = Quaternion.Euler(0,0,-45);
            foreach (var t in l.ship.GetComponentsInChildren<Transform>()) t.gameObject.layer = 8;
            l.ship.position = new Vector3(0,0,26);
            l.plume.SetActive(false);
            var earth = Shape("Earth limb",root,PrimitiveType.Sphere,new Vector3(-31,-22,66),new Vector3(48,48,48),Mat("Terminal_Screen"));
            earth.localRotation = Quaternion.Euler(0,0,20);
            var rng = new System.Random(419);
            for (int i = 0; i < 62; i++)
            {
                float x = (float)rng.NextDouble() * 132f - 66f, y = (float)rng.NextDouble() * 75f - 37.5f;
                float size = .035f + (float)rng.NextDouble()*.10f;
                Block("Star",root,new Vector3(x,y,65),Vector3.one*size,glow);
            }
            l.sparks = Mist("Contact sparks", root, new Vector3(1.9f,.7f,-.6f), new Color(1,.45f,.12f), false);
        }
        private static void Interior(DockingLevel l)
        {
            l.interior = new GameObject("Pressure bulkhead");
            Transform root = l.interior.transform;
            Block("Bulkhead",root,new Vector3(0,0,1.65f),new Vector3(30,15,.6f),dark);
            for (int i = -1; i<=1; i++)
            {
                Block("Cryogenic canister",root,new Vector3(i*1.12f,0,.8f),new Vector3(.96f,1.9f,.6f),white);
                Block("Sample seal",root,new Vector3(i*1.12f,.43f,.43f),new Vector3(.7f,.09f,.08f),cyan);
            }
            l.hatch = Group("Sliding hatch",root);
            Disc("Hatch plate",l.hatch,new Vector3(0,0,.05f),4.1f,.32f,steel);
            l.wheel = Group("Hatch handwheel",l.hatch);
            l.wheel.localPosition = new Vector3(0,-.15f,-.4f);
            Rim(l.wheel,.76f,.11f,.22f,20,orange);
            for(int i=0;i<3;i++) Radial(l.wheel,120*i,.38f,new Vector3(.09f,.76f,.18f),0f,dark);
            Disc("Hub",l.wheel,Vector3.zero,.29f,.26f,cyan);
            l.valve = Group("Emergency valve",root);
            l.valve.localPosition = new Vector3(-2.65f,.45f,-.55f);
            Rim(l.valve,.44f,.095f,.2f,12,orange);
            Block("Valve handle",l.valve,Vector3.zero,new Vector3(.81f,.1f,.25f),white);
            l.lever = Group("Third latch",root);
            l.lever.localPosition = new Vector3(2.55f,.8f,-.64f);
            Block("Latch rail",root,new Vector3(2.55f,0,0),new Vector3(.21f,2.2f,.23f),steel);
            Block("Latch grip",l.lever,Vector3.zero,new Vector3(.76f,.21f,.28f),orange);
            for (int i=0;i<3;i++)
            {
                var lamp = Disc("Lock light",root,new Vector3(-.52f+i*.52f,2.5f,-.1f),.23f,.09f,i==2 ? orange : cyan);
                if (i==2) l.thirdLight = lamp.GetComponent<Renderer>();
            }
            l.warning = orange;
            l.sealedLight = cyan;
            l.pointer = Group("Mechanical gripper",root).gameObject;
            for (int i=-1;i<=1;i+=2)
            {
                Block("Finger",l.pointer.transform,new Vector3(i*.15f,0,0),new Vector3(.06f,.33f,.06f),cyan);
                Block("Tip",l.pointer.transform,new Vector3(i*.11f,.15f,0),new Vector3(.12f,.06f,.06f),glow);
            }
            l.air = Mist("Seal leak", root, new Vector3(1.5f,.35f,-.85f), new Color(.43f,.86f,1f,.72f), true);
            l.air.transform.rotation = Quaternion.Euler(0,90,0);
            l.frost = Mist("Cold air",root, new Vector3(0,-.85f,-.4f), new Color(.68f,.85f,.95f,.65f), false);
        }
        private static ParticleSystem Mist(string name, Transform parent, Vector3 at, Color c, bool loop)
        {
            var p = Group(name, parent).gameObject.AddComponent<ParticleSystem>();
            p.transform.localPosition = at;
            p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.playOnAwake = false; main.loop = loop; main.duration = 1f;
            main.startColor = c; main.startSpeed = 2.5f; main.startSize = .055f; main.startLifetime = .6f;
            var shape = p.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.radius = .14f; shape.angle = 17f;
            var em = p.emission; em.rateOverTime = 65f;
            p.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Level2Shaft/Materials/Sparks.mat");
            return p;
        }
        private static Camera CameraAt(string name,float z,float fov)
        {
            var cam = new GameObject(name,typeof(Camera)).GetComponent<Camera>();
            cam.transform.position = new Vector3(0,0,z);
            cam.fieldOfView = fov; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.012f,.027f,.047f);
            return cam;
        }
        private static void Rim(Transform parent,float radius,float thickness,float depth,int count,Material mat)
        {
            float length = 2f * radius * Mathf.Tan(Mathf.PI/count);
            for (int i=0;i<count;i++) Radial(parent,i*360f/count,radius,new Vector3(length*1.025f,thickness,depth),0,mat);
        }
        private static void Radial(Transform parent,float degrees,float radius,Vector3 size,float z,Material mat)
        {
            var rot = Quaternion.Euler(0,0,-degrees);
            Block("Collar segment",parent,rot*(Vector3.up*radius)+Vector3.forward*z,size,mat).localRotation = rot;
        }
        private static Transform Disc(string name,Transform parent,Vector3 at,float diameter,float depth,Material mat)
        {
            var t = Shape(name,parent,PrimitiveType.Cylinder,at,new Vector3(diameter,depth/2f,diameter),mat);
            t.localRotation = Quaternion.Euler(90,0,0);
            return t;
        }
        private static Transform Block(string name,Transform parent,Vector3 at,Vector3 size,Material mat) =>
            Shape(name,parent,PrimitiveType.Cube,at,size,mat);
        private static Transform Shape(string name,Transform parent,PrimitiveType type,Vector3 at,Vector3 size,Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name; go.transform.SetParent(parent,false); go.transform.localPosition = at; go.transform.localScale = size;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go.transform;
        }
        private static Transform Group(string name,Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            return t;
        }
        private static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>(Materials+name+".mat");
        private static void Flag(Object component,string name,bool value)
        {
            var so = new SerializedObject(component);
            so.FindProperty(name).boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
