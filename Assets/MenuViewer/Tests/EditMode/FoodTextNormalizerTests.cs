using MenuViewer.Food;
using NUnit.Framework;

namespace MenuViewer.Tests.EditMode
{
    public sealed class FoodTextNormalizerTests
    {
        // ── Existing normalize tests ──────────────────────────────────────────

        [Test]
        public void Normalize_RemovesPricesPunctuationAndAccents()
        {
            var normalized = FoodTextNormalizer.Normalize("Crème Brûlée - 8.50!");
            Assert.AreEqual("creme brulee", normalized);
        }

        [Test]
        public void Normalize_HandlesEmptyText()
        {
            Assert.AreEqual(string.Empty, FoodTextNormalizer.Normalize("  "));
        }

        [Test]
        public void Normalize_HandlesMixedSeparators()
        {
            var normalized = FoodTextNormalizer.Normalize("Pad Thai / prawns + tamarind   $13.50");
            Assert.AreEqual("pad thai prawns tamarind", normalized);
        }

        [Test]
        public void IsLikelyDescription_FiltersLongMenuDescriptions()
        {
            const string description = "Fresh tomatoes with basil olive oil garlic toasted bread and sea salt";
            Assert.IsTrue(FoodTextNormalizer.IsLikelyDescription(description));
        }

        // ── OCR confusion tests ───────────────────────────────────────────────

        [Test]
        public void ApplyOcrConfusions_FixesRnToM()
        {
            // 'm' in the original text was OCR'd as "rn" at both character positions.
            var corrected = FoodTextNormalizer.ApplyOcrConfusions("rnushroorn risotto");
            Assert.AreEqual("mushroom risotto", corrected);
        }

        [Test]
        public void ApplyOcrConfusions_FixesVvToW()
        {
            var corrected = FoodTextNormalizer.ApplyOcrConfusions("vvatermelon juice");
            Assert.AreEqual("watermelon juice", corrected);
        }

        [Test]
        public void ApplyOcrConfusions_FixesOneToL()
        {
            var corrected = FoodTextNormalizer.ApplyOcrConfusions("1emon tart");
            Assert.AreEqual("lemon tart", corrected);
        }

        [Test]
        public void ApplyOcrConfusions_FixesZeroToO()
        {
            var corrected = FoodTextNormalizer.ApplyOcrConfusions("c0ffee cake");
            Assert.AreEqual("coffee cake", corrected);
        }

        [Test]
        public void ApplyOcrConfusions_FixesClToD()
        {
            // 'd' printed on the menu, OCR'd as "cl"
            var corrected = FoodTextNormalizer.ApplyOcrConfusions("cluck confit");
            Assert.AreEqual("duck confit", corrected);
        }

        [Test]
        public void ApplyOcrConfusions_ReturnsInputUnchangedWhenNoConfusionsPresent()
        {
            const string clean = "pad thai";
            Assert.AreEqual(clean, FoodTextNormalizer.ApplyOcrConfusions(clean));
        }

        [Test]
        public void ApplyOcrConfusions_HandlesEmptyInput()
        {
            Assert.AreEqual(string.Empty, FoodTextNormalizer.ApplyOcrConfusions(string.Empty));
            Assert.IsNull(FoodTextNormalizer.ApplyOcrConfusions(null));
        }
    }
}
