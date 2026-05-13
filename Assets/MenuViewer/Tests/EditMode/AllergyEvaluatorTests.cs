using MenuViewer.Food;
using MenuViewer.Preferences;
using NUnit.Framework;

namespace MenuViewer.Tests.EditMode
{
    public sealed class AllergyEvaluatorTests
    {
        private const float Threshold = FoodMatcher.DefaultMatchThreshold;

        private static FoodItemDefinition Item(params AllergyTag[] allergens)
        {
            return FoodItemDefinition.Create(
                id: "item",
                displayName: "Item",
                aliases: new[] { "item" },
                caloriesKcal: 100,
                allergens: allergens,
                dietTags: new DietTag[0]);
        }

        [Test]
        public void Evaluate_NullItem_ReturnsUnknown()
        {
            var user = new[] { AllergyTag.Gluten };

            var result = AllergyEvaluator.Evaluate(null, user, 1f, Threshold);

            Assert.AreEqual(AllergySafety.Unknown, result);
        }

        [Test]
        public void Evaluate_ItemContainsUserAllergen_ReturnsDangerous()
        {
            var item = Item(AllergyTag.Gluten, AllergyTag.Dairy);
            var user = new[] { AllergyTag.Gluten };

            var result = AllergyEvaluator.Evaluate(item, user, 1f, Threshold);

            Assert.AreEqual(AllergySafety.Dangerous, result);
        }

        [Test]
        public void Evaluate_SafeItemAboveThreshold_ReturnsSafe()
        {
            var item = Item(AllergyTag.Soy);
            var user = new[] { AllergyTag.Gluten };

            var result = AllergyEvaluator.Evaluate(item, user, 0.95f, Threshold);

            Assert.AreEqual(AllergySafety.Safe, result);
        }

        [Test]
        public void Evaluate_SafeItemBelowThreshold_ReturnsLowConfidence()
        {
            var item = Item(AllergyTag.Soy);
            var user = new[] { AllergyTag.Gluten };

            var result = AllergyEvaluator.Evaluate(item, user, 0.6f, Threshold);

            Assert.AreEqual(AllergySafety.LowConfidence, result);
        }

        [Test]
        public void Evaluate_DangerousWinsOverLowConfidence()
        {
            var item = Item(AllergyTag.Gluten);
            var user = new[] { AllergyTag.Gluten };

            var result = AllergyEvaluator.Evaluate(item, user, 0.4f, Threshold);

            Assert.AreEqual(AllergySafety.Dangerous, result);
        }

        [Test]
        public void Evaluate_EmptyUserAllergens_NeverDangerous()
        {
            var item = Item(AllergyTag.Gluten, AllergyTag.Dairy, AllergyTag.Nuts);
            var user = new AllergyTag[0];

            var result = AllergyEvaluator.Evaluate(item, user, 0.9f, Threshold);

            Assert.AreEqual(AllergySafety.Safe, result);
        }

        [Test]
        public void Evaluate_NullUserAllergens_NeverDangerous()
        {
            var item = Item(AllergyTag.Gluten);

            var result = AllergyEvaluator.Evaluate(item, null, 0.9f, Threshold);

            Assert.AreEqual(AllergySafety.Safe, result);
        }

        [Test]
        public void Evaluate_NoneTagOnItem_IgnoredAndNotMatched()
        {
            var item = Item(AllergyTag.None);
            var user = new[] { AllergyTag.None };

            var result = AllergyEvaluator.Evaluate(item, user, 0.9f, Threshold);

            Assert.AreEqual(AllergySafety.Safe, result);
        }
    }
}
