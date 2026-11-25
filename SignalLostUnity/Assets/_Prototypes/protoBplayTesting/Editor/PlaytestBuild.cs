using System;
using SignalLost.Prototypes.ProtoB;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace SignalLost.Editor.ProtoB
{
    public static class PlaytestBuild
    {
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
