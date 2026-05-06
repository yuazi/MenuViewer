using System.Collections.Generic;
using System.Text;
using MenuViewer.Food;
using UnityEngine;

namespace MenuViewer.Overlay
{
    public sealed class MenuOverlayController : MonoBehaviour
    {
        [SerializeField] private MenuDetectionPipeline pipeline;
        [SerializeField] private FoodCatalog catalog;

        private IReadOnlyList<FoodMatch> matches = new List<FoodMatch>();
        private IReadOnlyList<MenuViewer.Ocr.RecognizedTextLine> rawLines = new List<MenuViewer.Ocr.RecognizedTextLine>();
        private GUIStyle badgeStyle;
        private GUIStyle badgeTitleStyle;
        private GUIStyle chipStyle;
        private GUIStyle smallTextStyle;
        private GUIStyle panelStyle;
        private Texture2D pixelTexture;
        private readonly Dictionary<string, Texture2D> placeholderTextures = new Dictionary<string, Texture2D>();

        public bool ShowCalories { get; set; } = true;
        public bool ShowAllergies { get; set; } = true;
        public bool HighlightVegetarianVegan { get; set; } = true;
        public bool ShowDebugBoxes { get; set; }

        public void Configure(MenuDetectionPipeline detectionPipeline, FoodCatalog foodCatalog)
        {
            if (pipeline != null)
            {
                pipeline.StableMatchesUpdated -= HandleStableMatchesUpdated;
                pipeline.RawLinesUpdated -= HandleRawLinesUpdated;
            }

            pipeline = detectionPipeline;
            catalog = foodCatalog;

            if (pipeline != null)
            {
                matches = pipeline.CurrentStableMatches;
                rawLines = pipeline.CurrentRawLines;
                pipeline.StableMatchesUpdated += HandleStableMatchesUpdated;
                pipeline.RawLinesUpdated += HandleRawLinesUpdated;
            }
        }

        public string FormatBadgeText(FoodMatch match)
        {
            if (catalog == null || !catalog.TryGetItem(match.itemId, out var item))
            {
                return match.displayName;
            }

            var builder = new StringBuilder(item.DisplayName);

            if (ShowCalories && item.CaloriesKcal > 0)
            {
                builder.AppendLine();
                builder.Append(item.CaloriesKcal);
                builder.Append(" kcal");
            }

            if (ShowAllergies && item.Allergens.Length > 0)
            {
                builder.AppendLine();
                builder.Append("Allergy: ");
                builder.Append(string.Join(", ", AllergyCodes(item.Allergens)));
            }

            if (HighlightVegetarianVegan && item.DietTags.Length > 0)
            {
                builder.AppendLine();
                builder.Append(string.Join(", ", item.DietTags));
            }

            return builder.ToString();
        }

        private void OnDestroy()
        {
            if (pipeline != null)
            {
                pipeline.StableMatchesUpdated -= HandleStableMatchesUpdated;
                pipeline.RawLinesUpdated -= HandleRawLinesUpdated;
            }

            foreach (var texture in placeholderTextures.Values)
            {
                if (texture != null)
                {
                    Destroy(texture);
                }
            }
        }

        private void OnGUI()
        {
            EnsureStyles();
            DrawToggles();
            DrawRawOcrLines();

            if (matches == null)
            {
                return;
            }

            foreach (var match in matches)
            {
                DrawMatch(match);
            }
        }

        private void DrawToggles()
        {
            GUILayout.BeginArea(new Rect(12f, 12f, 320f, ShowDebugBoxes ? 244f : 160f), panelStyle);
            GUILayout.Label("AR Menu Viewer");
            ShowCalories = GUILayout.Toggle(ShowCalories, "Calories");
            ShowAllergies = GUILayout.Toggle(ShowAllergies, "Allergy alerts");
            HighlightVegetarianVegan = GUILayout.Toggle(HighlightVegetarianVegan, "Diet highlights");
            ShowDebugBoxes = GUILayout.Toggle(ShowDebugBoxes, "OCR boxes");
            DrawOcrStatus();
            GUILayout.EndArea();
        }

        private void DrawOcrStatus()
        {
            if (pipeline == null)
            {
                GUILayout.Label("OCR: waiting for pipeline", smallTextStyle);
                return;
            }

            var status = pipeline.CurrentOcrStatus;
            var lineCount = rawLines?.Count ?? 0;
            var matchCount = matches?.Count ?? 0;
            GUILayout.Label($"OCR lines {lineCount} | dishes {matchCount} | frame {status.frameId}", smallTextStyle);

            if (status.attemptCount > 1 || status.rotationDegrees != 0)
            {
                GUILayout.Label($"rotation {status.rotationDegrees} | attempts {status.attemptCount}", smallTextStyle);
            }

            if (status.HasError)
            {
                GUILayout.Label(status.errorMessage, smallTextStyle);
            }

            if (!ShowDebugBoxes || rawLines == null)
            {
                return;
            }

            var limit = Mathf.Min(4, rawLines.Count);
            for (var index = 0; index < limit; index++)
            {
                GUILayout.Label(Trim(rawLines[index].text, 34), smallTextStyle);
            }
        }

        private void DrawRawOcrLines()
        {
            if (!ShowDebugBoxes || rawLines == null)
            {
                return;
            }

            foreach (var line in rawLines)
            {
                DrawOutline(NormalizedToScreenRect(line.normalizedRect), new Color(0.35f, 0.8f, 1f, 0.8f), 1.5f);
            }
        }

        private void DrawMatch(FoodMatch match)
        {
            var sourceRect = NormalizedToScreenRect(match.normalizedRect);
            var alpha = Mathf.Clamp01(match.visibleAlpha <= 0f ? 1f : match.visibleAlpha);

            if (ShowDebugBoxes)
            {
                DrawOutline(sourceRect, new Color(1f, 0.9f, 0.1f, alpha), 2f);
            }

            var badgeRect = new Rect(
                Mathf.Min(Screen.width - 230f, sourceRect.xMax + 12f),
                Mathf.Clamp(sourceRect.y - 14f, 12f, Screen.height - 110f),
                220f,
                92f);

            if (catalog == null || !catalog.TryGetItem(match.itemId, out var item))
            {
                DrawFadedBox(badgeRect, FormatBadgeText(match), alpha, GetBadgeColor(match), badgeStyle);
                return;
            }

            var previousColor = GUI.backgroundColor;
            var previousGuiColor = GUI.color;
            GUI.backgroundColor = WithAlpha(GetBadgeColor(match), 0.94f * alpha);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Box(badgeRect, GUIContent.none, badgeStyle);

            var thumbnailRect = new Rect(badgeRect.x + 10f, badgeRect.y + 12f, 34f, 34f);
            GUI.DrawTexture(thumbnailRect, GetPlaceholderTexture(item), ScaleMode.StretchToFill);
            GUI.Label(new Rect(badgeRect.x + 52f, badgeRect.y + 8f, badgeRect.width - 62f, 24f), item.DisplayName, badgeTitleStyle);

            var y = badgeRect.y + 34f;
            if (ShowCalories && item.CaloriesKcal > 0)
            {
                GUI.Label(new Rect(badgeRect.x + 52f, y, 150f, 18f), item.CaloriesKcal + " kcal", smallTextStyle);
                y += 18f;
            }

            if (HighlightVegetarianVegan && item.DietTags.Length > 0)
            {
                GUI.Label(new Rect(badgeRect.x + 52f, y, 150f, 18f), string.Join(", ", item.DietTags), smallTextStyle);
            }

            if (ShowAllergies && item.Allergens.Length > 0)
            {
                DrawAllergyChips(new Rect(badgeRect.x + 10f, badgeRect.yMax - 24f, badgeRect.width - 20f, 18f), item.Allergens, alpha);
            }

            GUI.backgroundColor = previousColor;
            GUI.color = previousGuiColor;
        }

        private void DrawFadedBox(Rect rect, string text, float alpha, Color backgroundColor, GUIStyle style)
        {
            var previousColor = GUI.backgroundColor;
            var previousGuiColor = GUI.color;
            GUI.backgroundColor = WithAlpha(backgroundColor, alpha);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Box(rect, text, style);
            GUI.backgroundColor = previousColor;
            GUI.color = previousGuiColor;
        }

        private void DrawAllergyChips(Rect rect, AllergyTag[] allergens, float alpha)
        {
            var x = rect.x;
            foreach (var allergen in allergens)
            {
                if (allergen == AllergyTag.None)
                {
                    continue;
                }

                var code = AllergyCode(allergen);
                var width = Mathf.Max(34f, chipStyle.CalcSize(new GUIContent(code)).x + 14f);
                var chipRect = new Rect(x, rect.y, width, rect.height);
                var previousColor = GUI.backgroundColor;
                var previousGuiColor = GUI.color;
                GUI.backgroundColor = WithAlpha(AllergyColor(allergen), 0.9f * alpha);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Box(chipRect, code, chipStyle);
                GUI.backgroundColor = previousColor;
                GUI.color = previousGuiColor;
                x += width + 4f;

                if (x > rect.xMax - 28f)
                {
                    return;
                }
            }
        }

        private Color GetBadgeColor(FoodMatch match)
        {
            if (!HighlightVegetarianVegan || catalog == null || !catalog.TryGetItem(match.itemId, out var item))
            {
                return new Color(1f, 0.96f, 0.86f, 0.94f);
            }

            foreach (var tag in item.DietTags)
            {
                if (tag == DietTag.Vegan)
                {
                    return new Color(0.56f, 0.9f, 0.62f, 0.94f);
                }

                if (tag == DietTag.Vegetarian)
                {
                    return new Color(0.72f, 0.9f, 0.52f, 0.94f);
                }
            }

            return new Color(1f, 0.96f, 0.86f, 0.94f);
        }

        private void HandleStableMatchesUpdated(IReadOnlyList<FoodMatch> stableMatches)
        {
            matches = stableMatches;
        }

        private void HandleRawLinesUpdated(IReadOnlyList<MenuViewer.Ocr.RecognizedTextLine> recognizedLines)
        {
            rawLines = recognizedLines;
        }

        private void EnsureStyles()
        {
            if (badgeStyle != null)
            {
                return;
            }

            badgeStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 16,
                wordWrap = true,
                padding = new RectOffset(10, 10, 8, 8)
            };

            badgeTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.black }
            };

            smallTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 12,
                wordWrap = false,
                normal = { textColor = Color.black }
            };

            chipStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                padding = new RectOffset(4, 4, 1, 1),
                normal = { textColor = Color.white }
            };

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 14,
                padding = new RectOffset(10, 10, 8, 8)
            };

            pixelTexture = new Texture2D(1, 1);
            pixelTexture.SetPixel(0, 0, Color.white);
            pixelTexture.Apply();
        }

        private void DrawOutline(Rect rect, Color color, float thickness)
        {
            var previousColor = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), pixelTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), pixelTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), pixelTexture);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), pixelTexture);
            GUI.color = previousColor;
        }

        private static Rect NormalizedToScreenRect(Rect normalized)
        {
            return new Rect(
                normalized.x * Screen.width,
                (1f - normalized.y - normalized.height) * Screen.height,
                normalized.width * Screen.width,
                normalized.height * Screen.height);
        }

        private Texture2D GetPlaceholderTexture(FoodItemDefinition item)
        {
            if (placeholderTextures.TryGetValue(item.Id, out var texture) && texture != null)
            {
                return texture;
            }

            texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, ColorFromId(item.Id));
            texture.Apply();
            placeholderTextures[item.Id] = texture;
            return texture;
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }

        private static string[] AllergyCodes(AllergyTag[] allergens)
        {
            var codes = new List<string>();
            foreach (var allergen in allergens)
            {
                if (allergen != AllergyTag.None)
                {
                    codes.Add(AllergyCode(allergen));
                }
            }

            return codes.ToArray();
        }

        private static string AllergyCode(AllergyTag allergen)
        {
            switch (allergen)
            {
                case AllergyTag.Gluten:
                    return "GLU";
                case AllergyTag.Dairy:
                    return "MILK";
                case AllergyTag.Egg:
                    return "EGG";
                case AllergyTag.Fish:
                    return "FISH";
                case AllergyTag.Nuts:
                case AllergyTag.Peanuts:
                    return "NUT";
                case AllergyTag.Soy:
                    return "SOY";
                case AllergyTag.Shellfish:
                    return "SHELL";
                default:
                    return allergen.ToString().ToUpperInvariant();
            }
        }

        private static Color AllergyColor(AllergyTag allergen)
        {
            switch (allergen)
            {
                case AllergyTag.Gluten:
                    return new Color(0.62f, 0.38f, 0.16f);
                case AllergyTag.Dairy:
                    return new Color(0.18f, 0.44f, 0.86f);
                case AllergyTag.Egg:
                    return new Color(0.9f, 0.61f, 0.08f);
                case AllergyTag.Fish:
                case AllergyTag.Shellfish:
                    return new Color(0.08f, 0.5f, 0.65f);
                case AllergyTag.Nuts:
                case AllergyTag.Peanuts:
                    return new Color(0.62f, 0.25f, 0.12f);
                case AllergyTag.Soy:
                    return new Color(0.24f, 0.48f, 0.24f);
                default:
                    return new Color(0.35f, 0.35f, 0.35f);
            }
        }

        private static Color ColorFromId(string id)
        {
            var hash = string.IsNullOrEmpty(id) ? 0 : id.GetHashCode();
            var hue = Mathf.Abs(hash % 360) / 360f;
            return Color.HSVToRGB(hue, 0.55f, 0.9f);
        }

        private static string Trim(string value, int maxCharacters)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxCharacters)
            {
                return value;
            }

            return value.Substring(0, Mathf.Max(0, maxCharacters - 1)) + "...";
        }
    }
}
