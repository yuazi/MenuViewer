using System.Collections.Generic;

namespace MenuViewer.Food
{
    public sealed class UserAllergenProfile
    {
        private readonly HashSet<AllergyTag> _allergens = new HashSet<AllergyTag>();

        public bool Contains(AllergyTag tag) => tag != AllergyTag.None && _allergens.Contains(tag);

        public void Set(AllergyTag tag, bool active)
        {
            if (active) _allergens.Add(tag);
            else _allergens.Remove(tag);
        }

        public bool HasAnyOf(AllergyTag[] tags)
        {
            foreach (var tag in tags)
                if (Contains(tag)) return true;
            return false;
        }
    }
}
