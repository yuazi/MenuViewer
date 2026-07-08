using MenuViewer.Ocr;
using NUnit.Framework;
using UnityEngine;

namespace MenuViewer.Tests.EditMode
{
    public sealed class OcrLineRectSmootherTests
    {
        private static RecognizedTextLine Line(string text, Rect rect)
        {
            return new RecognizedTextLine(text, 0.9f, rect, 1.0, 1);
        }

        [Test]
        public void FirstFrame_PassesRectsThroughUnchanged()
        {
            var smoother = new OcrLineRectSmoother();
            var rect = new Rect(0.1f, 0.2f, 0.3f, 0.05f);

            var result = smoother.Smooth(new[] { Line("Pad Thai", rect) });

            Assert.That(result, Has.Count.EqualTo(1));
            Assert.That(result[0].normalizedRect, Is.EqualTo(rect));
        }

        [Test]
        public void SmallJitter_IsBlendedTowardPreviousRect()
        {
            var smoother = new OcrLineRectSmoother(blendFactor: 0.5f);
            smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.10f, 0.20f, 0.30f, 0.05f)) });

            var result = smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.12f, 0.22f, 0.32f, 0.07f)) });

            var rect = result[0].normalizedRect;
            Assert.That(rect.x, Is.EqualTo(0.11f).Within(1e-4f));
            Assert.That(rect.y, Is.EqualTo(0.21f).Within(1e-4f));
            Assert.That(rect.width, Is.EqualTo(0.31f).Within(1e-4f));
            Assert.That(rect.height, Is.EqualTo(0.06f).Within(1e-4f));
        }

        [Test]
        public void SmoothingIsRecursive_JitterDampsAcrossFrames()
        {
            var smoother = new OcrLineRectSmoother(blendFactor: 0.5f);
            smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.10f, 0.20f, 0.30f, 0.05f)) });
            smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.12f, 0.20f, 0.30f, 0.05f)) });

            var result = smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.10f, 0.20f, 0.30f, 0.05f)) });

            // 0.10 -> 0.11 -> blend of (0.11, 0.10) = 0.105: still converging, not oscillating.
            Assert.That(result[0].normalizedRect.x, Is.EqualTo(0.105f).Within(1e-4f));
        }

        [Test]
        public void LargeJump_SnapsToNewRect()
        {
            var smoother = new OcrLineRectSmoother(blendFactor: 0.5f, snapDistance: 0.08f);
            smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.10f, 0.20f, 0.30f, 0.05f)) });

            var moved = new Rect(0.10f, 0.60f, 0.30f, 0.05f);
            var result = smoother.Smooth(new[] { Line("Pad Thai", moved) });

            Assert.That(result[0].normalizedRect, Is.EqualTo(moved));
        }

        [Test]
        public void DifferentText_IsNotBlended()
        {
            var smoother = new OcrLineRectSmoother(blendFactor: 0.5f);
            smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.10f, 0.20f, 0.30f, 0.05f)) });

            var rect = new Rect(0.11f, 0.21f, 0.30f, 0.05f);
            var result = smoother.Smooth(new[] { Line("Green Curry", rect) });

            Assert.That(result[0].normalizedRect, Is.EqualTo(rect));
        }

        [Test]
        public void DuplicateTexts_EachClaimsNearestPreviousLine()
        {
            var smoother = new OcrLineRectSmoother(blendFactor: 0.5f);
            smoother.Smooth(new[]
            {
                Line("Coffee", new Rect(0.10f, 0.10f, 0.20f, 0.05f)),
                Line("Coffee", new Rect(0.10f, 0.50f, 0.20f, 0.05f)),
            });

            var result = smoother.Smooth(new[]
            {
                Line("Coffee", new Rect(0.10f, 0.52f, 0.20f, 0.05f)),
                Line("Coffee", new Rect(0.10f, 0.12f, 0.20f, 0.05f)),
            });

            Assert.That(result[0].normalizedRect.y, Is.EqualTo(0.51f).Within(1e-4f));
            Assert.That(result[1].normalizedRect.y, Is.EqualTo(0.11f).Within(1e-4f));
        }

        [Test]
        public void EmptyFrame_ResetsHistorySoNextFrameSnaps()
        {
            var smoother = new OcrLineRectSmoother(blendFactor: 0.5f);
            smoother.Smooth(new[] { Line("Pad Thai", new Rect(0.10f, 0.20f, 0.30f, 0.05f)) });
            var empty = smoother.Smooth(System.Array.Empty<RecognizedTextLine>());

            var rect = new Rect(0.12f, 0.22f, 0.30f, 0.05f);
            var result = smoother.Smooth(new[] { Line("Pad Thai", rect) });

            Assert.That(empty, Is.Empty);
            Assert.That(result[0].normalizedRect, Is.EqualTo(rect));
        }

        [Test]
        public void NullInput_ReturnsEmpty()
        {
            var smoother = new OcrLineRectSmoother();

            Assert.That(smoother.Smooth(null), Is.Empty);
        }
    }
}
