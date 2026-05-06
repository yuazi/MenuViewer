using System.IO;
using UnityEditor;
using UnityEngine;

namespace MenuViewer.Editor
{
    public static class MenuViewerBuildCommands
    {
        private const string ScenePath = "Assets/Scenes/MenuViewer.unity";
        private const string IosBuildPath = "Builds/iOS";

        [MenuItem("Menu Viewer/Build iOS")]
        public static void BuildIos()
        {
            Directory.CreateDirectory(IosBuildPath);
            MenuViewerProjectSetup.ConfigureIosArKit();

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = IosBuildPath,
                target = BuildTarget.iOS,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"MenuViewer iOS build result: {report.summary.result}");

            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }
    }
}
