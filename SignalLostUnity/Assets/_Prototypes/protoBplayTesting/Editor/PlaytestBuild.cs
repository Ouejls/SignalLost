using System;
using System.Linq;
using SignalLost.Core.Arm;
using SignalLost.Prototypes.Departure;
using SignalLost.Prototypes.PhoneTerminal;
using SignalLost.Prototypes.ProtoB;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SignalLost.Editor.ProtoB
{
    public static class PlaytestBuild
    {
        [MenuItem("SignalLost/展演/从待机大厅试玩")]
        public static void PlayExhibition()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(PlaytestRun.Exhibition);
            EditorApplication.isPlaying = true;
        }

        public static void GenerateLobby()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Standby display", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .046f, .067f);
            var network = new GameObject("SignalLostSession", typeof(DepartureSession), typeof(Terminal), typeof(TerminalOverlay), typeof(HandTransport));
            var terminal = new SerializedObject(network.GetComponent<Terminal>());
            terminal.FindProperty("enableHandEndpoint").boolValue = true;
            terminal.ApplyModifiedPropertiesWithoutUndo();
            var overlay = new SerializedObject(network.GetComponent<TerminalOverlay>());
            overlay.FindProperty("visible").boolValue = false;
            overlay.FindProperty("textColor").colorValue = new Color(0.75f, 0.9f, 0.95f);
            overlay.ApplyModifiedPropertiesWithoutUndo();
            var hand = new SerializedObject(network.GetComponent<HandTransport>());
            hand.FindProperty("debugOverlay").boolValue = false;
            hand.ApplyModifiedPropertiesWithoutUndo();
            new GameObject("Exhibition standby", typeof(ArkLobby));
            if (!EditorSceneManager.SaveScene(scene, PlaytestRun.Exhibition)) throw new InvalidOperationException(PlaytestRun.Exhibition);
            if (!EditorBuildSettings.scenes.Any(s => s.path == PlaytestRun.Exhibition))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Append(new EditorBuildSettingsScene(PlaytestRun.Exhibition, true)).ToArray();
        }

        [MenuItem("SignalLost/展演/同步展演场景构建列表")]
        public static void EnsureExhibitionBuildSettings()
        {
            string[] required =
            {
                PlaytestRun.Exhibition, PlaytestRun.Maintenance, PlaytestRun.Shaft,
                PlaytestRun.Corridor, PlaytestRun.Eva, PlaytestRun.Finale
            };
            var list = EditorBuildSettings.scenes.ToList();
            bool changed = false;
            foreach (var path in required)
            {
                var idx = list.FindIndex(s => s.path == path);
                if (idx < 0)
                {
                    list.Add(new EditorBuildSettingsScene(path, true));
                    changed = true;
                }
                else if (!list[idx].enabled)
                {
                    list[idx].enabled = true;
                    changed = true;
                }
            }
            if (changed)
            {
                EditorBuildSettings.scenes = list.ToArray();
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[Exhibition] BuildSettings 展演场景列表已同步（含 Corridor 过场）");
        }

        [MenuItem("SignalLost/展演/构建 Windows 展演版")]
        public static void BuildExhibition()
        {
            EnsureExhibitionBuildSettings();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { PlaytestRun.Exhibition, PlaytestRun.Maintenance, PlaytestRun.Shaft, PlaytestRun.Corridor, PlaytestRun.Eva, PlaytestRun.Finale },
                locationPathName = "Builds/ArkExhibition/SignalLost.exe",
                target = BuildTarget.StandaloneWindows64
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("展演版构建失败 " + report.summary.result);
        }

        [MenuItem("SignalLost/前三关试玩/构建 Windows 试玩版")]
        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { PlaytestRun.Entry, PlaytestRun.Maintenance, PlaytestRun.Shaft, PlaytestRun.Eva },
                locationPathName = "Builds/protoBplayTesting/protoBplayTesting.exe",
                target = BuildTarget.StandaloneWindows64,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("前三关试玩构建失败：" + report.summary.result);
        }
    }
}
