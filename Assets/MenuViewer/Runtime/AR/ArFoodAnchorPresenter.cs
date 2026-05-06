using System.Collections.Generic;
using MenuViewer.Food;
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

        private static readonly List<ARRaycastHit> RaycastHits = new List<ARRaycastHit>();

        private readonly Dictionary<string, GameObject> activeViews = new Dictionary<string, GameObject>();

        public void Configure(
            MenuDetectionPipeline detectionPipeline,
            FoodCatalog foodCatalog,
            ARRaycastManager arRaycastManager,
            Camera camera)
        {
            if (pipeline != null)
            {
                pipeline.StableMatchesUpdated -= HandleStableMatchesUpdated;
            }

            pipeline = detectionPipeline;
            catalog = foodCatalog;
            raycastManager = arRaycastManager;
            arCamera = camera;

            if (pipeline != null)
            {
                pipeline.StableMatchesUpdated += HandleStableMatchesUpdated;
            }
        }

        private void OnDestroy()
        {
            if (pipeline != null)
            {
                pipeline.StableMatchesUpdated -= HandleStableMatchesUpdated;
            }
        }

        private void HandleStableMatchesUpdated(IReadOnlyList<FoodMatch> matches)
        {
            var currentIds = new HashSet<string>();

            foreach (var match in matches)
            {
                if (catalog == null || !catalog.TryGetItem(match.itemId, out var item))
                {
                    continue;
                }

                currentIds.Add(match.itemId);
                var pose = ResolvePose(match);

                if (!activeViews.TryGetValue(match.itemId, out var view) || view == null)
                {
                    view = CreateView(item);
                    activeViews[match.itemId] = view;
                }

                view.transform.SetPositionAndRotation(pose.position, pose.rotation);
                var alpha = Mathf.Clamp01(match.visibleAlpha <= 0f ? 1f : match.visibleAlpha);
                view.transform.localScale = Vector3.one * item.DefaultScaleMeters * Mathf.Lerp(0.65f, 1f, alpha);
                SetViewAlpha(view, alpha);
            }

            var staleIds = new List<string>();
            foreach (var pair in activeViews)
            {
                if (!currentIds.Contains(pair.Key))
                {
                    staleIds.Add(pair.Key);
                    Destroy(pair.Value);
                }
            }

            foreach (var id in staleIds)
            {
                activeViews.Remove(id);
            }
        }

        private Pose ResolvePose(FoodMatch match)
        {
            var center = new Vector2(
                (match.normalizedRect.x + match.normalizedRect.width * 0.5f) * Screen.width,
                (1f - match.normalizedRect.y - match.normalizedRect.height * 0.5f) * Screen.height);

            if (raycastManager != null
                && raycastManager.Raycast(center, RaycastHits, TrackableType.PlaneWithinPolygon))
            {
                return RaycastHits[0].pose;
            }

            if (arCamera != null)
            {
                var viewportPoint = new Vector3(center.x / Screen.width, center.y / Screen.height, 1.2f);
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
