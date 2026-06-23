using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.ARKit;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;

namespace MenuViewer.Editor
{
    public static class MenuViewerProjectSetup
    {
        private const string ArKitLoaderType = "UnityEngine.XR.ARKit.ARKitLoader";
        internal const string CameraUsageDescription = "AR Menu Viewer uses the camera to read menu text and place food overlays.";
        private const string IosBundleIdentifier = "com.yusufabdulaziz.menuviewer";
        private const string DevelopmentTeamId = "KYRZ6H4Q2U";
        internal const string MinimumIosVersion = "15.0";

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
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, IosBundleIdentifier);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.iOS.cameraUsageDescription = CameraUsageDescription;
            PlayerSettings.iOS.targetOSVersionString = MinimumIosVersion;
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            PlayerSettings.iOS.appleDeveloperTeamID = DevelopmentTeamId;
            // Fixed portrait keeps the interface orientation unambiguous from the first
            // frame. With auto-rotation, the ARKit input provider can latch a stale
            // orientation while the runtime rig is created before the window settles,
            // leaving every device pose rolled 90° relative to the portrait projection —
            // AR content then swings around the view axis instead of sticking to surfaces.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            // Disallow every other orientation so the lock is airtight regardless of how
            // fast a device boots the AR session — a stray allowed rotation lets faster
            // phones / newer iOS settle into a non-portrait orientation and roll all 3D
            // content 90° while the camera feed (display-matrix path) stays upright.
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            SetRequiresArKitSupport();
            // Everything in this app is generated at runtime, so no scene asset references
            // the Standard shader and Unity would strip it — primitives (food models) then
            // render magenta on device.
            EnsureAlwaysIncludedShader("Standard");

            var arKitSettings = ARKitSettings.GetOrCreateSettings();
            arKitSettings.requirement = ARKitSettings.Requirement.Required;
            ARKitSettings.currentSettings = arKitSettings;

            if (!XRPackageMetadataStore.AssignLoader(managerSettings, ArKitLoaderType, BuildTargetGroup.iOS))
            {
                Debug.LogWarning("MenuViewer could not assign the ARKit loader. Confirm the ARKit XR Plugin package and iOS Build Support are installed.");
            }

            EditorUtility.SetDirty(generalSettings);
            EditorUtility.SetDirty(managerSettings);
            EditorUtility.SetDirty(arKitSettings);
            AssetDatabase.SaveAssets();
            Debug.Log("MenuViewer iOS ARKit XR settings are configured.");
        }

        private static void EnsureAlwaysIncludedShader(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning($"MenuViewer could not find shader '{shaderName}' to add to Always Included Shaders.");
                return;
            }

            var graphicsSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0];
            var serializedSettings = new SerializedObject(graphicsSettings);
            var alwaysIncluded = serializedSettings.FindProperty("m_AlwaysIncludedShaders");
            for (var i = 0; i < alwaysIncluded.arraySize; i++)
            {
                if (alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                {
                    return;
                }
            }

            alwaysIncluded.InsertArrayElementAtIndex(alwaysIncluded.arraySize);
            alwaysIncluded.GetArrayElementAtIndex(alwaysIncluded.arraySize - 1).objectReferenceValue = shader;
            serializedSettings.ApplyModifiedProperties();
        }

        private static void SetRequiresArKitSupport()
        {
            var requiresArKitSupport = typeof(PlayerSettings.iOS).GetProperty(
                "requiresARKitSupport",
                BindingFlags.Public | BindingFlags.Static);
            if (requiresArKitSupport != null && requiresArKitSupport.PropertyType == typeof(bool))
            {
                requiresArKitSupport.SetValue(null, true);
                return;
            }

            Debug.LogWarning("MenuViewer could not set PlayerSettings.iOS.requiresARKitSupport. The post-build step will still add the ARKit device capability.");
        }

        private static XRGeneralSettingsPerBuildTarget GetOrCreateBuildTargetSettings()
        {
            var method = typeof(XRGeneralSettingsPerBuildTarget).GetMethod("GetOrCreate", BindingFlags.NonPublic | BindingFlags.Static);
            return (XRGeneralSettingsPerBuildTarget)method.Invoke(null, null);
        }
    }
}
