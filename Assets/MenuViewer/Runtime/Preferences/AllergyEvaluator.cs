using System.Collections.Generic;
using System.Linq;
using MenuViewer.Food;

namespace MenuViewer.Preferences
{
    public enum AllergySafety
    {
        Unknown,
        Safe,
        LowConfidence,
        Dangerous
    }

    public static class AllergyEvaluator
    {
        public static AllergySafety Evaluate(
            FoodItemDefinition item,
            IReadOnlyCollection<AllergyTag> userAllergens,
            float matchScore,
            float confidenceThreshold)
        {
            if (item == null)
            {
                return AllergySafety.Unknown;
            }

            if (userAllergens != null && userAllergens.Count > 0)
            {
                foreach (var tag in item.Allergens)
                {
                    if (tag == AllergyTag.None)
                    {
                        continue;
                    }

                    if (userAllergens.Contains(tag))
                    {
                        return AllergySafety.Dangerous;
                    }
                }
            }

            return matchScore < confidenceThreshold ? AllergySafety.LowConfidence : AllergySafety.Safe;
        }
    }
}
