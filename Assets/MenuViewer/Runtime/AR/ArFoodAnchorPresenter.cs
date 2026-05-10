using System.Collections.Generic;
using MenuViewer.Food;
using MenuViewer.Ocr;
using MenuViewer.Overlay;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace MenuViewer.AR
{
    public sealed class ArFoodAnchorPresenter : MonoBehaviour
    {
        [SerializeField] private MenuDetectionPipeline pipeline;
        [SerializeField] private FoodCatalog catalog;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private Camera arCamera;
        [SerializeField] private MenuTapSelectionController tapController;

        private static readonly List<ARRaycastHit> RaycastHits = new List<ARRaycastHit>();

        private GameObject activeView;
        private string activeItemId;

        public void Configure(
            MenuDetectionPipeline detectionPipeline,
            FoodCatalog foodCatalog,
            ARRaycastManager arRaycastManager,
            Camera camera,
            MenuTapSelectionController tapSelectionController = null)
        {
            if (tapController != null)
            {
                tapController.SelectionChanged -= HandleSelectionChanged;
            }

            pipeline = detectionPipeline;
            catalog = foodCatalog;
            raycastManager = arRaycastManager;
            arCamera = camera;
            tapController = tapSelectionController;

            ClearView();

            if (tapController != null)
            {
                tapController.SelectionChanged += HandleSelectionChanged;
                HandleSelectionChanged(tapController.Current);
            }
        }

        private void OnDestroy()
        {
            if (tapController != null)
            {
                tapController.SelectionChanged -= HandleSelectionChanged;
            }

            ClearView();
        }

        private void HandleSelectionChanged(MenuTapSelectionController.TapSelection? selection)
        {
            if (!selection.HasValue || !selection.Value.hasItem)
            {
                ClearView();
                return;
            }

            var match = selection.Value.match;
            if (catalog == null || !catalog.TryGetItem(match.itemId, out var item))
            {
                ClearView();
                return;
            }

            if (activeView == null || activeItemId != match.itemId)
            {
                ClearView();
                activeView = CreateView(item);
                activeItemId = match.itemId;
            }

            var pose = ResolvePose(match);
            activeView.transform.SetPositionAndRotation(pose.position, pose.rotation);
            activeView.transform.localScale = Vector3.one * item.DefaultScaleMeters * 0.45f;
            SetViewAlpha(activeView, 0.92f);
        }

        private void ClearView()
        {
            if (activeView != null)
            {
                Destroy(activeView);
            }

            activeView = null;
            activeItemId = null;
        }

        private Pose ResolvePose(FoodMatch match)
        {
            var status = pipeline != null ? pipeline.CurrentOcrStatus : default;
            var rect = OcrScreenRectMapper.NormalizedToScreenRect(match.normalizedRect, Screen.width, Screen.height, status);
            var screenCenter = new Vector2(rect.center.x, Screen.height - rect.center.y);

            if (raycastManager != null
                && raycastManager.Raycast(screenCenter, RaycastHits, TrackableType.PlaneWithinPolygon))
            {
                return RaycastHits[0].pose;
            }

            if (arCamera != null)
            {
                var viewportPoint = new Vector3(screenCenter.x / Screen.width, screenCenter.y / Screen.height, 1.6f);
                var worldPoint = arCamera.ViewportToWorldPoint(viewportPoint);
                return new Pose(worldPoint, Quaternion.LookRotation(worldPoint - arCamera.transform.position, Vector3.up));
            }

            return new Pose(Vector3.forward, Quaternion.identity);
        }

        private static GameObject CreateView(FoodItemDefinition item)
        {
            if (item.ModelPrefab != null)
            {
                return Instantiate(item.ModelPrefab);
            }

            var root = new GameObject(item.DisplayName + " AR View");
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            plate.name = "Plate";
            plate.transform.SetParent(root.transform, false);
            plate.transform.localScale = new Vector3(1.45f, 0.08f, 1.45f);
            ApplyColor(plate, new Color(0.94f, 0.92f, 0.86f));

            var food = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            food.name = "Food Placeholder";
            food.transform.SetParent(root.transform, false);
            food.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            food.transform.localScale = new Vector3(1f, 0.34f, 1f);
            ApplyColor(food, ColorFromId(item.Id));

            var labelObject = new GameObject("Label");
            labelObject.transform.SetParent(root.transform, false);
            labelObject.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            var text = labelObject.AddComponent<TextMesh>();
            text.text = item.DisplayName;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.characterSize = 0.16f;
            text.color = Color.black;

            return root;
        }

        private static void ApplyColor(GameObject target, Color color)
        {
            var renderer = target.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = color;
                ConfigureTransparentMaterial(renderer.material);
            }
        }

        private static void SetViewAlpha(GameObject view, float alpha)
        {
            var renderers = view.GetComponentsInChildren<Renderer>();
            foreach (var renderer in renderers)
            {
                var material = renderer.material;
                var color = material.color;
                color.a = alpha;
                material.color = color;
                ConfigureTransparentMaterial(material);
            }

            var textMeshes = view.GetComponentsInChildren<TextMesh>();
            foreach (var textMesh in textMeshes)
            {
                var color = textMesh.color;
                color.a = alpha;
                textMesh.color = color;
            }
        }

        private static void ConfigureTransparentMaterial(Material material)
        {
            if (material == null)
            {
                return;
            }

            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        private static Color ColorFromId(string id)
        {
            var hash = string.IsNullOrEmpty(id) ? 0 : id.GetHashCode();
            var hue = Mathf.Abs(hash % 360) / 360f;
            return Color.HSVToRGB(hue, 0.55f, 0.9f);
        }
    }
}
