using System.IO;
using MenuViewer.AR;
using MenuViewer.Food;
using UnityEngine;

namespace MenuViewer.Editor
{
    /// <summary>
    /// Offscreen visual verification for the GLB integration: builds a food view exactly the
    /// way <c>ArFoodAnchorPresenter</c> does (CreateView + DefaultScaleMeters), renders it to a
    /// PNG, and reports its on-table size. Run headless via
    /// <c>-executeMethod MenuViewer.Editor.FoodModelPreviewCapture.CaptureRamen</c>.
    /// </summary>
    public static class FoodModelPreviewCapture
    {
        public static void CaptureRamen()
        {
            Capture("chicken_ramen", "/tmp/menuviewer-ramen-preview.png");
        }

        private static void Capture(string itemId, string outputPath)
        {
            var catalog = DemoFoodCatalogFactory.CreateCatalog();
            FoodItemDefinition item = null;
            foreach (var candidate in catalog.Items)
            {
                if (candidate.Id == itemId)
                {
                    item = candidate;
                    break;
                }
            }

            if (item == null)
            {
                Debug.LogError($"[PreviewCapture] item '{itemId}' not found.");
                return;
            }

            Debug.Log($"[PreviewCapture] item={item.Id} hasModelPrefab={item.ModelPrefab != null} " +
                      $"defaultScaleMeters={item.DefaultScaleMeters}");

            // Build + scale exactly like the presenter (anchor root at identity, view scaled).
            var view = ProceduralFoodModelFactory.CreateView(item);
            view.transform.position = Vector3.zero;
            view.transform.rotation = Quaternion.identity;
            view.transform.localScale = Vector3.one * item.DefaultScaleMeters;

            // Report the real-world bounds the user will see on the table.
            if (TryGetWorldBounds(view, out var b))
            {
                Debug.Log($"[PreviewCapture] world size (m): " +
                          $"x={b.size.x:F3} y={b.size.y:F3} z={b.size.z:F3}; bottomY={b.min.y:F3}");
            }

            RenderToPng(view, outputPath);
            Object.DestroyImmediate(view);
            Debug.Log($"[PreviewCapture] wrote {outputPath}");
        }

        private static void RenderToPng(GameObject target, string outputPath)
        {
            if (!TryGetWorldBounds(target, out var bounds))
            {
                Debug.LogError("[PreviewCapture] target has no renderers.");
                return;
            }

            var lightGo = new GameObject("PreviewLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var camGo = new GameObject("PreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.6f, 0.6f, 0.62f);
            cam.orthographic = false;
            cam.fieldOfView = 45f;

            // Frame the model from a 3/4 front-above angle so size + orientation are obvious.
            var size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            var distance = size * 2.6f + 0.05f;
            var dir = new Vector3(0.6f, 0.55f, -1f).normalized;
            camGo.transform.position = bounds.center + dir * distance;
            camGo.transform.LookAt(bounds.center);
            cam.nearClipPlane = 0.001f;
            cam.farClipPlane = distance * 4f + 1f;

            const int res = 512;
            var rt = new RenderTexture(res, res, 24);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(res, res, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
            tex.Apply();
            RenderTexture.active = null;

            File.WriteAllBytes(outputPath, tex.EncodeToPNG());

            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
        }

        private static bool TryGetWorldBounds(GameObject go, out Bounds bounds)
        {
            bounds = default;
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return false;
            }

            bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return true;
        }
    }
}
