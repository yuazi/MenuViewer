using MenuViewer.AR;
using MenuViewer.Food;
using MenuViewer.Ocr;
using MenuViewer.Overlay;
using MenuViewer.Simulation;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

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

            var arSessionObject = new GameObject("AR Session");
            arSessionObject.AddComponent<ARSession>();
            Object.DontDestroyOnLoad(arSessionObject);

            var originObject = new GameObject("XR Origin");
            Object.DontDestroyOnLoad(originObject);
            var origin = originObject.AddComponent<XROrigin>();
            var raycastManager = originObject.AddComponent<ARRaycastManager>();
            originObject.AddComponent<ARPlaneManager>();

            var cameraObject = new GameObject("AR Camera");
            cameraObject.transform.SetParent(originObject.transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 20f;
            cameraObject.AddComponent<AudioListener>();
            var cameraManager = cameraObject.AddComponent<ARCameraManager>();
            cameraObject.AddComponent<ARCameraBackground>();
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

            var overlay = servicesObject.AddComponent<MenuOverlayController>();
            overlay.Configure(pipeline, catalog, tapController, allergenProfile, allergenPicker);

            var anchorPresenter = servicesObject.AddComponent<ArFoodAnchorPresenter>();
            anchorPresenter.Configure(pipeline, catalog, raycastManager, camera, tapController);

            if (!allergenProfile.HasCompletedFirstLaunch)
            {
                allergenPicker.ShowFirstLaunch();
            }

            _ = cameraManager;
        }
    }
}
