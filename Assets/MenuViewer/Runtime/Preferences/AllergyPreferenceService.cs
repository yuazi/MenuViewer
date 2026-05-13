using System;
using System.Collections.Generic;
using System.Text;
using MenuViewer.Food;
using UnityEngine;

namespace MenuViewer.Preferences
{
    public sealed class AllergyPreferenceService : MonoBehaviour
    {
        private const string AllergensKey = "MenuViewer.Allergens.v1";
        private const string FirstLaunchKey = "MenuViewer.FirstLaunchDone.v1";

        private readonly HashSet<AllergyTag> allergens = new HashSet<AllergyTag>();
        private bool loaded;

        public event Action AllergensChanged;

        public bool HasCompletedFirstLaunch { get; private set; }
        public IReadOnlyCollection<AllergyTag> Allergens => allergens;

        public bool IsAllergen(AllergyTag tag) => allergens.Contains(tag);

        public void SetAllergens(IEnumerable<AllergyTag> next)
        {
            allergens.Clear();
            if (next != null)
            {
                foreach (var tag in next)
                {
                    if (tag != AllergyTag.None)
                    {
                        allergens.Add(tag);
                    }
                }
            }

            Save();
            AllergensChanged?.Invoke();
        }

        public void CompleteFirstLaunch()
        {
            if (HasCompletedFirstLaunch)
            {
                return;
            }

            HasCompletedFirstLaunch = true;
            PlayerPrefs.SetInt(FirstLaunchKey, 1);
            PlayerPrefs.Save();
        }

        private void Awake()
        {
            Load();
        }

        private void Load()
        {
            if (loaded)
            {
                return;
            }

            loaded = true;
            HasCompletedFirstLaunch = PlayerPrefs.GetInt(FirstLaunchKey, 0) == 1;

            allergens.Clear();
            var raw = PlayerPrefs.GetString(AllergensKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            foreach (var token in raw.Split(','))
            {
                if (int.TryParse(token, out var value) && Enum.IsDefined(typeof(AllergyTag), value))
                {
                    var tag = (AllergyTag)value;
                    if (tag != AllergyTag.None)
                    {
                        allergens.Add(tag);
                    }
                }
            }
        }

        private void Save()
        {
            var builder = new StringBuilder();
            var first = true;
            foreach (var tag in allergens)
            {
                if (!first)
                {
                    builder.Append(',');
                }

                builder.Append((int)tag);
                first = false;
            }

            PlayerPrefs.SetString(AllergensKey, builder.ToString());
            PlayerPrefs.Save();
        }
    }
}
