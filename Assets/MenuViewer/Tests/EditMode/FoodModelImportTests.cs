using MenuViewer.AR;
using MenuViewer.Food;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MenuViewer.Tests.EditMode
{
    /// <summary>
    /// Verifies the GLB integration fixes: imported models are rescaled to the procedural
    /// plate footprint (so they don't render as a speck) and the portrait camera-pose
    /// compensation rolls 3D content back upright.
    /// </summary>
    public sealed class FoodModelImportTests
    {
        private const float PlateFootprint = 1.5f;

        [Test]
        public void ImportedModel_TinyPrefab_IsScaledUpToPlateFootprint()
        {
            // Authored ~5 cm across — without normalization the presenter's 0.12 multiplier
            // would collapse it to a speck.
            var view = BuildViewFromPrefab(0.05f);

            var footprint = HorizontalFootprint(view);
            Assert.That(footprint, Is.EqualTo(PlateFootprint).Within(0.05f),
                "Tiny imported model should be scaled up to the plate footprint.");

            Object.DestroyImmediate(view);
        }

        [Test]
        public void ImportedModel_HugePrefab_IsScaledDownToPlateFootprint()
        {
            // Authored 4 m across — without normalization it would render as a wall.
            var view = BuildViewFromPrefab(4f);

            var footprint = HorizontalFootprint(view);
            Assert.That(footprint, Is.EqualTo(PlateFootprint).Within(0.05f),
                "Oversized imported model should be scaled down to the plate footprint.");

            Object.DestroyImmediate(view);
        }

        // These dishes ship with imported GLB models under Resources/FoodModels. If one of
        // these fails, the .glb was moved/renamed out of the Resources path the catalog
        // references and the dish silently falls back to the procedural primitive model.
        [TestCase("caesar_salad")]
        [TestCase("chicken_ramen")]
        [TestCase("salmon_sushi")]
        [TestCase("chocolate_cake")]
        public void DemoCatalog_DishWithImportedModel_ResolvesItsPrefab(string itemId)
        {
            var catalog = DemoFoodCatalogFactory.CreateCatalog();

            Assert.IsTrue(catalog.TryGetItem(itemId, out var item));
            Assert.IsNotNull(item.ModelPrefab,
                $"{itemId} should reference an imported GLB model from Resources/FoodModels.");

            Object.DestroyImmediate(catalog);
        }

        [Test]
        public void SensorToScreenRotation_Portrait_RollsContentNinetyDegrees()
        {
            var q = ArCameraPoseDriver.SensorToScreenRotation(ScreenOrientation.Portrait);
            // Portrait correction is a +90° roll about the camera forward (view) axis.
            var expected = Quaternion.AngleAxis(90f, Vector3.forward);
            Assert.That(Quaternion.Angle(q, expected), Is.LessThan(0.01f));
        }

        [Test]
        public void SensorToScreenRotation_LandscapeRight_IsIdentity()
        {
            // ARKit's native sensor frame is landscape-right, so no correction there.
            var q = ArCameraPoseDriver.SensorToScreenRotation(ScreenOrientation.LandscapeRight);
            Assert.That(Quaternion.Angle(q, Quaternion.identity), Is.LessThan(0.01f));
        }

        private static GameObject BuildViewFromPrefab(float prefabSizeMeters)
        {
            var prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prefab.transform.localScale = Vector3.one * prefabSizeMeters;

            var item = FoodItemDefinition.Create(
                "test_dish",
                "Test Dish",
                new[] { "test dish" },
                500,
                new AllergyTag[0],
                new DietTag[0],
                modelPrefab: prefab);

            var view = ProceduralFoodModelFactory.CreateView(item);
            Object.DestroyImmediate(prefab);
            return view;
        }

        private static float HorizontalFootprint(GameObject view)
        {
            var bounds = WorldBounds(view);
            return Mathf.Max(bounds.size.x, bounds.size.z);
        }

        private static Bounds WorldBounds(GameObject view)
        {
            var renderers = view.GetComponentsInChildren<Renderer>();
            Assert.That(renderers.Length, Is.GreaterThan(0), "View should have renderers.");
            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return bounds;
        }
    }
}
