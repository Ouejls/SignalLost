using System;
using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Level2Shaft;
using SignalLost.Prototypes.Level4Docking.Editor;
using SignalLost.Prototypes.PhoneTerminal;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SignalLost.Prototypes.Departure.Editor
{
    public static class DepartureSceneBuilder
    {
        [MenuItem("SignalLost/远航准备/从第四关开始试玩")]
        public static void PlayDeparture()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(DockingSceneBuilder.ScenePath);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("SignalLost/远航准备/生成第四至六关")]
        public static void Generate()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            DockingSceneBuilder.Build();
            Build("Level5Reactor",typeof(ReactorStation));
            Build("Level6Ignition",typeof(IgnitionStation));
            EditorSceneManager.OpenScene(DockingSceneBuilder.ScenePath);
        }

        [MenuItem("SignalLost/远航准备/构建第四至六关 Windows 试玩版")]
        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { DockingSceneBuilder.ScenePath, "Assets/_Prototypes/Departure/Level5Reactor.unity",
                    "Assets/_Prototypes/Departure/Level6Ignition.unity" },
                locationPathName = "Builds/DepartureWindows/SignalLost-Departure.exe",
                target = BuildTarget.StandaloneWindows64
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("第四至六关构建失败：" + report.summary.result);
        }

        private static void Build(string name, Type controller)
        {
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Observation",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
            camera.tag="MainCamera";
            camera.transform.position=Vector3.back*10;
            camera.orthographic=true;
            camera.orthographicSize=4.3f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.025f,.05f,.065f);
            var light=new GameObject("Bay lights",typeof(Light)).GetComponent<Light>();
            light.type=LightType.Directional;
            light.transform.rotation=Quaternion.Euler(22,-30,0);
            light.intensity=1.6f;
            var net=new GameObject("SignalLostSession",typeof(SignalLost.Prototypes.Departure.DepartureSession),typeof(Terminal),typeof(TerminalOverlay),typeof(HandTransport));
            Flag(net.GetComponent<Terminal>(),"enableHandEndpoint",true);
            Flag(net.GetComponent<TerminalOverlay>(),"visible",false);
            Flag(net.GetComponent<HandTransport>(),"debugOverlay",false);
            var obj=new GameObject(name,typeof(ShaftTilt),typeof(ArmInputRouter),typeof(ShaftSounds),controller);
            obj.GetComponent<DepartureStation>().surface=AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Prototypes/Corridor/Materials/M_Ext_White.mat");
            string path="Assets/_Prototypes/Departure/"+name+".unity";
            if(!EditorSceneManager.SaveScene(scene,path)) throw new InvalidOperationException("Scene save failed: "+path);
            if(!EditorBuildSettings.scenes.Any(s=>s.path==path))
                EditorBuildSettings.scenes=EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(path,true)).ToArray();
        }
        private static void Flag(UnityEngine.Object obj,string field,bool value)
        {
            var data=new SerializedObject(obj);
            data.FindProperty(field).boolValue=value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
