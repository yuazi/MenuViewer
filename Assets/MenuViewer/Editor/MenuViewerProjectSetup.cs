using System.Reflection;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;

namespace MenuViewer.Editor
{
    public static class MenuViewerProjectSetup
    {
        private const string ArKitLoaderType = "UnityEngine.XR.ARKit.ARKitLoader";
        private const string CameraUsageDescription = "AR Menu Viewer uses the camera to read menu text and place food overlays.";
        private const string IosBundleIdentifier = "com.yusufabdulaziz.menuviewer";
        private const string MinimumIosVersion = "15.0";

        [MenuItem("Menu Viewer/Configure iOS ARKit")]
        public static void ConfigureIosArKit()
        {
            var settings = GetOrCreateBuildTargetSettings();
            if (!settings.HasManagerSettingsForBuildTarget(BuildTargetGroup.iOS))
            {
                settings.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.iOS);
            }

            var generalSettings = settings.SettingsForBuildTarget(BuildTargetGroup.iOS);
            var managerSettings = settings.ManagerSettingsForBuildTarget(BuildTargetGroup.iOS);
            generalSettings.InitManagerOnStart = true;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, IosBundleIdentifier);
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.iOS.cameraUsageDescription = CameraUsageDescription;
            PlayerSettings.iOS.targetOSVersionString = MinimumIosVersion;

            if (!XRPackageMetadataStore.AssignLoader(managerSettings, ArKitLoaderType, BuildTargetGroup.iOS))
            {
                Debug.LogWarning("MenuViewer could not assign the ARKit loader. Confirm the ARKit XR Plugin package and iOS Build Support are installed.");
            }

            EditorUtility.SetDirty(generalSettings);
            EditorUtility.SetDirty(managerSettings);
            AssetDatabase.SaveAssets();
            Debug.Log("MenuViewer iOS ARKit XR settings are configured.");
        }

        private static XRGeneralSettingsPerBuildTarget GetOrCreateBuildTargetSettings()
        {
            var method = typeof(XRGeneralSettingsPerBuildTarget).GetMethod("GetOrCreate", BindingFlags.NonPublic | BindingFlags.Static);
            return (XRGeneralSettingsPerBuildTarget)method.Invoke(null, null);
        }
    }
}
