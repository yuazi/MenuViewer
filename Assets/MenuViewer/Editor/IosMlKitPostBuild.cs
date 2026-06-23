using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;

#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

namespace MenuViewer.Editor
{
    public static class IosMlKitPostBuild
    {
        [PostProcessBuild(1000)]
        public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

#if UNITY_IOS
            UpdateInfoPlist(pathToBuiltProject);
            UpdateXcodeProject(pathToBuiltProject);
            WritePodfile(pathToBuiltProject);
#else
            UnityEngine.Debug.LogWarning("iOS post-build skipped because Unity iOS Build Support is not installed.");
#endif
        }

#if UNITY_IOS
        private static void UpdateInfoPlist(string pathToBuiltProject)
        {
            var plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("NSCameraUsageDescription", MenuViewerProjectSetup.CameraUsageDescription);
            EnsureRequiredDeviceCapability(plist.root, "arkit");
            plist.WriteToFile(plistPath);
        }

        private static void UpdateXcodeProject(string pathToBuiltProject)
        {
            var projectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);

            var mainTarget = project.GetUnityMainTargetGuid();
            var frameworkTarget = project.GetUnityFrameworkTargetGuid();

            project.SetBuildProperty(mainTarget, "IPHONEOS_DEPLOYMENT_TARGET", MenuViewerProjectSetup.MinimumIosVersion);
            project.SetBuildProperty(frameworkTarget, "IPHONEOS_DEPLOYMENT_TARGET", MenuViewerProjectSetup.MinimumIosVersion);
            project.SetBuildProperty(mainTarget, "CODE_SIGN_STYLE", "Automatic");
            project.SetBuildProperty(frameworkTarget, "CODE_SIGN_STYLE", "Automatic");
            project.SetBuildProperty(frameworkTarget, "CLANG_ENABLE_MODULES", "YES");
            ApplyDevelopmentTeam(project, mainTarget);
            ApplyDevelopmentTeam(project, frameworkTarget);
            EnsureIl2CppStaticLibraryLinked(project, frameworkTarget);

            project.WriteToFile(projectPath);
        }

        private static void ApplyDevelopmentTeam(PBXProject project, string targetGuid)
        {
            var teamId = PlayerSettings.iOS.appleDeveloperTeamID;
            if (!string.IsNullOrEmpty(teamId))
            {
                project.SetBuildProperty(targetGuid, "DEVELOPMENT_TEAM", teamId);
            }
        }

        private static void EnsureIl2CppStaticLibraryLinked(PBXProject project, string frameworkTarget)
        {
            const string libraryName = "il2cpp.a";
            var fileGuid = project.FindFileGuidByProjectPath(libraryName);
            if (string.IsNullOrEmpty(fileGuid))
            {
                fileGuid = project.AddFile(libraryName, libraryName, PBXSourceTree.Build);
            }

            project.AddFileToBuild(frameworkTarget, fileGuid);
        }

        private static void EnsureRequiredDeviceCapability(PlistElementDict root, string capability)
        {
            if (!root.values.TryGetValue("UIRequiredDeviceCapabilities", out var capabilitiesElement))
            {
                capabilitiesElement = root.CreateArray("UIRequiredDeviceCapabilities");
            }

            var capabilities = capabilitiesElement.AsArray();
            foreach (var existing in capabilities.values)
            {
                if (existing.AsString() == capability)
                {
                    return;
                }
            }

            capabilities.AddString(capability);
        }

        private static void WritePodfile(string pathToBuiltProject)
        {
            var podfilePath = Path.Combine(pathToBuiltProject, "Podfile");
            if (File.Exists(podfilePath))
            {
                var existing = File.ReadAllText(podfilePath);
                var updated = existing;

                if (!updated.Contains("GoogleMLKit/TextRecognition"))
                {
                    if (updated.Contains("target 'UnityFramework' do"))
                    {
                        updated = updated.Replace(
                            "target 'UnityFramework' do",
                            "target 'UnityFramework' do\n  use_frameworks! :linkage => :static\n  pod 'GoogleMLKit/TextRecognition'");
                    }
                    else
                    {
                        updated +=
@"
target 'UnityFramework' do
  use_frameworks! :linkage => :static
  pod 'GoogleMLKit/TextRecognition'
end
";
                    }
                }

                if (!updated.Contains("post_install do |installer|"))
                {
                    updated +=
$@"
post_install do |installer|
  installer.pods_project.targets.each do |target|
    target.build_configurations.each do |config|
      config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '{MenuViewerProjectSetup.MinimumIosVersion}'
    end
  end
end
";
                }

                if (updated != existing)
                {
                    File.WriteAllText(podfilePath, updated);
                }

                return;
            }

            File.WriteAllText(podfilePath,
$@"source 'https://cdn.cocoapods.org/'
platform :ios, '{MenuViewerProjectSetup.MinimumIosVersion}'

target 'UnityFramework' do
  use_frameworks! :linkage => :static
  pod 'GoogleMLKit/TextRecognition'
end

target 'Unity-iPhone' do
  use_frameworks! :linkage => :static
end

post_install do |installer|
  installer.pods_project.targets.each do |target|
    target.build_configurations.each do |config|
      config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '{MenuViewerProjectSetup.MinimumIosVersion}'
    end
  end
end
");
        }
#endif
    }
}
