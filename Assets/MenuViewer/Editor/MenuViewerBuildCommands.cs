using System.IO;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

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
                return;
            }

            InstallCocoaPods();
        }

        private static void InstallCocoaPods()
        {
            var podExecutable = ResolvePodExecutable();
            if (string.IsNullOrEmpty(podExecutable))
            {
                Debug.LogWarning("CocoaPods was not found. Run `pod install` in Builds/iOS before opening the Xcode workspace.");
                return;
            }

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = podExecutable,
                    Arguments = "install",
                    WorkingDirectory = Path.GetFullPath(IosBuildPath),
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                }
            };

            process.Start();
            var output = process.StandardOutput.ReadToEnd();
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (!string.IsNullOrWhiteSpace(output))
            {
                Debug.Log(output);
            }

            if (process.ExitCode == 0)
            {
                Debug.Log("CocoaPods install completed. Open Builds/iOS/Unity-iPhone.xcworkspace to run on device.");
                return;
            }

            Debug.LogError($"CocoaPods install failed with exit code {process.ExitCode}.\n{errors}");
            EditorApplication.Exit(1);
        }

        private static string ResolvePodExecutable()
        {
            if (File.Exists("/opt/homebrew/bin/pod"))
            {
                return "/opt/homebrew/bin/pod";
            }

            if (File.Exists("/usr/local/bin/pod"))
            {
                return "/usr/local/bin/pod";
            }

            return null;
        }
    }
}
