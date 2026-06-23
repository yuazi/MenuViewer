using MenuViewer.AR;
using MenuViewer.Food;
using MenuViewer.Ocr;
using MenuViewer.Overlay;
using MenuViewer.Simulation;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace MenuViewer.Bootstrap
{
    public static class MenuViewerBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void CreateRuntime()
        {
            if (Object.FindAnyObjectByType<MenuDetectionPipeline>() != null)
            {
                return;
            }

            var catalog = DemoFoodCatalogFactory.CreateCatalog();

            var lightObject = new GameObject("Directional Light");
            Object.DontDestroyOnLoad(lightObject);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var arSessionObject = new GameObject("AR Session");
            var arSession = arSessionObject.AddComponent<ARSession>();
            arSession.matchFrameRateRequested = true;
            arSession.requestedTrackingMode = TrackingMode.PositionAndRotation;
            arSessionObject.AddComponent<ARInputManager>();
            var coachingOverlay = arSessionObject.AddComponent<ArCoachingOverlayConfigurator>();
            coachingOverlay.Configure(arSession);
            Object.DontDestroyOnLoad(arSessionObject);

            var originObject = new GameObject("XR Origin");
            Object.DontDestroyOnLoad(originObject);
            var origin = originObject.AddComponent<XROrigin>();
            var raycastManager = originObject.AddComponent<ARRaycastManager>();
            var planeManager = originObject.AddComponent<ARPlaneManager>();
            // Detection stays off until the user presses "Scan table" (ArFoodAnchorPresenter.
            // BeginSurfaceScan); ArPlaneVisualizationController.ApplyDetectionMode turns it on at
            // that point so the table plane isn't tainted by planes formed while the camera is
            // still aimed at the menu sheet during scanning/selection.
            planeManager.requestedDetectionMode = PlaneDetectionMode.None;
            var anchorManager = originObject.AddComponent<ARAnchorManager>();
            var planeVisualizer = originObject.AddComponent<ArPlaneVisualizationController>();
            planeVisualizer.Configure(planeManager);
            var meshManager = TryCreateMeshManager(originObject);

            var cameraObject = new GameObject("AR Camera");
            cameraObject.transform.SetParent(originObject.transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 20f;
            cameraObject.AddComponent<AudioListener>();
            // ARKit exposes the device pose only through HandheldARInputDevice (no XRHMD),
            // and delivers it in the landscape sensor frame — ArCameraPoseDriver applies the
            // missing portrait compensation that TrackedPoseDriver does not.
            cameraObject.AddComponent<ArCameraPoseDriver>();
            var cameraManager = cameraObject.AddComponent<ARCameraManager>();
            cameraManager.autoFocusRequested = true;
            cameraObject.AddComponent<ARCameraBackground>();
            TryConfigureEnvironmentDepth(cameraObject);
            origin.Camera = camera;

            var servicesObject = new GameObject("Menu Viewer Services");
            Object.DontDestroyOnLoad(servicesObject);
            var pipeline = servicesObject.AddComponent<MenuDetectionPipeline>();

            IOcrService ocrService;
            if (Application.platform == RuntimePlatform.IPhonePlayer)
            {
                ocrService = cameraObject.AddComponent<ArCameraFrameOcrService>();
            }
            else
            {
                ocrService = servicesObject.AddComponent<FakeOcrService>();
                Debug.Log("MenuViewer is using FakeOcrService in the editor and non-iOS builds.");
            }

            pipeline.Configure(ocrService, catalog);

            var tapController = servicesObject.AddComponent<MenuTapSelectionController>();
            tapController.Configure(pipeline, catalog);

            var allergenProfile = new UserAllergenProfile();
            allergenProfile.Load();

            var allergenPicker = servicesObject.AddComponent<AllergenPickerOverlay>();
            allergenPicker.Configure(allergenProfile);
            tapController.InputBlocked = () => allergenPicker.IsVisible;

            var surfacePlacement = servicesObject.AddComponent<ArSurfacePlacementController>();
            surfacePlacement.Configure(raycastManager, camera, meshManager);

            var anchorPresenter = servicesObject.AddComponent<ArFoodAnchorPresenter>();
            anchorPresenter.Configure(catalog, raycastManager, camera, tapController, anchorManager, meshManager, surfacePlacement);
            anchorPresenter.InputBlocked = () => allergenPicker.IsVisible;
            planeVisualizer.BindPlacement(anchorPresenter);

            var overlay = servicesObject.AddComponent<MenuOverlayController>();
            overlay.Configure(pipeline, catalog, tapController, allergenProfile, allergenPicker, anchorPresenter, planeVisualizer, surfacePlacement);

            tapController.TapBlockedAt = guiPoint => overlay.IsGuiPointOverUi(guiPoint);
            anchorPresenter.TapBlockedAt = screenPoint =>
                overlay.IsGuiPointOverUi(new Vector2(screenPoint.x, Screen.height - screenPoint.y));

            if (!allergenProfile.HasCompletedFirstLaunch)
            {
                allergenPicker.ShowFirstLaunch();
            }
        }

        private static void TryConfigureEnvironmentDepth(GameObject cameraObject)
        {
            var occlusionSubsystem = GetLoadedSubsystem<XROcclusionSubsystem>();
            var descriptor = occlusionSubsystem?.subsystemDescriptor;
            if (descriptor == null
                || !ShouldRequestOptionalArCapability(descriptor.environmentDepthImageSupported))
            {
                return;
            }

            var occlusionManager = cameraObject.AddComponent<AROcclusionManager>();
            occlusionManager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            occlusionManager.environmentDepthTemporalSmoothingRequested =
                ShouldRequestOptionalArCapability(descriptor.environmentDepthTemporalSmoothingSupported);
        }

        private static ARMeshManager TryCreateMeshManager(GameObject originObject)
        {
            if (GetLoadedSubsystem<XRMeshSubsystem>() == null)
            {
                return null;
            }

            var meshObject = new GameObject("AR Mesh Manager");
            // Must stay at scale 1: ARMeshManager applies this transform's scale to every
            // generated mesh, so any other value moves the mesh-raycast fallback surfaces
            // away from their real-world positions.
            meshObject.transform.SetParent(originObject.transform, false);

            var meshManager = meshObject.AddComponent<ARMeshManager>();
            meshManager.meshPrefab = CreateInvisibleMeshColliderPrefab(meshObject.transform);
            meshManager.density = 0.25f;
            meshManager.normals = true;
            meshManager.tangents = false;
            meshManager.textureCoordinates = false;
            meshManager.colors = false;
            meshManager.concurrentQueueSize = 2;
#if UNITY_6000_4_OR_NEWER
            meshManager.submeshClassificationEnabled = true;
#endif
            return meshManager;
        }

        public static bool ShouldRequestOptionalArCapability(Supported support)
        {
            return support == Supported.Supported || support == Supported.Unknown;
        }

        private static MeshFilter CreateInvisibleMeshColliderPrefab(Transform parent)
        {
            var meshPrefabObject = new GameObject("AR Mesh Collider Prefab");
            meshPrefabObject.transform.SetParent(parent, false);
            meshPrefabObject.SetActive(false);
            var meshFilter = meshPrefabObject.AddComponent<MeshFilter>();
            meshPrefabObject.AddComponent<MeshCollider>();
            return meshFilter;
        }

        private static TSubsystem GetLoadedSubsystem<TSubsystem>() where TSubsystem : class, ISubsystem
        {
            var xrManager = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            var loader = xrManager != null ? xrManager.activeLoader : null;
            return loader != null ? loader.GetLoadedSubsystem<TSubsystem>() : null;
        }
    }
}
