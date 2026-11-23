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

        [MenuItem("SignalLost/关卡 4 白模/生成手动对接场景")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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
            var net = new GameObject("SignalLostSession", typeof(SignalLost.Prototypes.Departure.DepartureSession),typeof(Terminal), typeof(TerminalOverlay), typeof(HandTransport));
            Flag(net.GetComponent<Terminal>(), "enableHandEndpoint", true);
            Flag(net.GetComponent<TerminalOverlay>(), "visible", false);
            Flag(net.GetComponent<HandTransport>(), "debugOverlay", false);
            var environment = level.gameObject.AddComponent<DockingEnvironment>();
            environment.steel = Mat("Silver_Brushed");
            environment.dark = Mat("Ext_Steel");
            environment.white = Mat("Ext_White");
            environment.cyan = Mat("Emissive_Cyan");
            environment.orange = Mat("Emissive_Orange");
            environment.glow = Mat("Emissive_White");
            environment.earthSurface = Mat("Terminal_Screen");
            environment.sparkMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Prototypes/Level2Shaft/Materials/Sparks.mat");
            environment.Populate();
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
        private static Camera CameraAt(string name,float z,float fov)
        {
            var cam = new GameObject(name,typeof(Camera)).GetComponent<Camera>();
            cam.transform.position = new Vector3(0,0,z);
            cam.fieldOfView = fov; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.012f,.027f,.047f);
            return cam;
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
