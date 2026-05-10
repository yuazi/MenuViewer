using System.Collections;
using System;
using System.Collections.Generic;
using MenuViewer.AR;
using MenuViewer.Food;
using MenuViewer.Ocr;
using MenuViewer.Overlay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MenuViewer.Tests.PlayMode
{
    public sealed class MenuDetectionPipelinePlayModeTests
    {
        [UnityTest]
        public IEnumerator Pipeline_PublishesStableMatchesFromFakeOcr()
        {
            var services = new GameObject("Pipeline Test");
            var fakeOcr = new ManualOcrService();
            var pipeline = services.AddComponent<MenuDetectionPipeline>();
            var catalog = DemoFoodCatalogFactory.CreateCatalog();
            pipeline.Configure(fakeOcr, catalog);

            var lines = new[]
            {
                new RecognizedTextLine("Caesar Salad 9.90", 1f, new Rect(0.1f, 0.2f, 0.4f, 0.1f), 0.1, 1)
            };

            fakeOcr.Emit(lines);
            yield return null;
            Assert.AreEqual(1, pipeline.CurrentCandidateMatches.Count);
            Assert.AreEqual("caesar_salad", pipeline.CurrentCandidateMatches[0].itemId);
            Assert.AreEqual(0, pipeline.CurrentStableMatches.Count);

            fakeOcr.Emit(new[]
            {
                new RecognizedTextLine("Caesar Salad 9.90", 1f, new Rect(0.1f, 0.2f, 0.4f, 0.1f), 0.6, 2)
            });
            yield return null;

            Assert.AreEqual(1, pipeline.CurrentStableMatches.Count);
            Assert.AreEqual("caesar_salad", pipeline.CurrentStableMatches[0].itemId);

            UnityEngine.Object.Destroy(services);
        }

        [UnityTest]
        public IEnumerator Pipeline_PublishesRawUnknownTextWithoutFoodMatch()
        {
            var services = new GameObject("Raw OCR Test");
            var fakeOcr = new ManualOcrService();
            var pipeline = services.AddComponent<MenuDetectionPipeline>();
            var catalog = DemoFoodCatalogFactory.CreateCatalog();
            pipeline.Configure(fakeOcr, catalog);

            fakeOcr.Emit(new[]
            {
                new RecognizedTextLine("Sparkling Water 4.50", 1f, new Rect(0.1f, 0.2f, 0.4f, 0.1f), 0.1, 1)
            });
            yield return null;

            Assert.AreEqual(1, pipeline.CurrentRawLines.Count);
            Assert.AreEqual("Sparkling Water 4.50", pipeline.CurrentRawLines[0].text);
            Assert.AreEqual(0, pipeline.CurrentCandidateMatches.Count);
            Assert.AreEqual(0, pipeline.CurrentStableMatches.Count);

            UnityEngine.Object.Destroy(services);
        }

        [UnityTest]
        public IEnumerator Overlay_FormatsTogglesIntoBadgeText()
        {
            var services = new GameObject("Overlay Test");
            var overlay = services.AddComponent<MenuOverlayController>();
            var catalog = DemoFoodCatalogFactory.CreateCatalog();
            overlay.Configure(null, catalog);
            overlay.ShowCalories = true;
            overlay.ShowAllergies = true;
            overlay.HighlightVegetarianVegan = true;

            var badgeText = overlay.FormatBadgeText(new FoodMatch(
                "margherita_pizza",
                "Margherita Pizza",
                "Margherita Pizza",
                1f,
                new Rect(0.1f, 0.2f, 0.4f, 0.1f),
                0.1,
                1,
                true,
                2));

            Assert.That(badgeText, Does.Contain("Margherita Pizza"));
            Assert.That(badgeText, Does.Contain("850 kcal"));
            Assert.That(badgeText, Does.Contain("GLU"));
            Assert.That(badgeText, Does.Contain("MILK"));
            Assert.That(badgeText, Does.Contain("Vegetarian"));

            UnityEngine.Object.Destroy(services);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ArPresenter_CreatesPlaceholderOnlyForTappedKnownDish()
        {
            var services = new GameObject("AR Presenter Test");
            var fakeOcr = new ManualOcrService();
            var pipeline = services.AddComponent<MenuDetectionPipeline>();
            var catalog = DemoFoodCatalogFactory.CreateCatalog();
            pipeline.Configure(fakeOcr, catalog);

            var tapController = services.AddComponent<MenuTapSelectionController>();
            tapController.Configure(pipeline, catalog);

            var presenter = services.AddComponent<ArFoodAnchorPresenter>();
            presenter.Configure(pipeline, catalog, null, null, tapController);

            var line = new RecognizedTextLine("Caesar Salad 9.90", 1f, new Rect(0.1f, 0.2f, 0.4f, 0.1f), 0.1, 1);
            fakeOcr.Emit(new[]
            {
                line
            });
            yield return null;

            fakeOcr.Emit(new[]
            {
                new RecognizedTextLine("Caesar Salad 9.90", 1f, new Rect(0.1f, 0.2f, 0.4f, 0.1f), 0.6, 2)
            });
            yield return null;

            Assert.IsNull(GameObject.Find("Caesar Salad AR View"));

            tapController.HandleTap(
                new Vector2(300f, 250f),
                1000,
                1000,
                pipeline.CurrentRawLines,
                pipeline.CurrentCandidateMatches,
                catalog,
                0.7);

            var view = GameObject.Find("Caesar Salad AR View");
            Assert.IsNotNull(view);

            UnityEngine.Object.Destroy(view);
            UnityEngine.Object.Destroy(services);
            yield return null;
        }

        private sealed class ManualOcrService : IOcrService
        {
            public event Action<IReadOnlyList<RecognizedTextLine>> OnLinesRecognized;

            public void Start()
            {
            }

            public void Stop()
            {
            }

            public void Emit(IReadOnlyList<RecognizedTextLine> lines)
            {
                OnLinesRecognized?.Invoke(lines);
            }
        }
    }
}
