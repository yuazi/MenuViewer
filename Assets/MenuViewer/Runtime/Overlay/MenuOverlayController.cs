using System.Collections.Generic;
using System.Text;
using MenuViewer.Food;
using UnityEngine;

namespace MenuViewer.Overlay
{
    public sealed class MenuOverlayController : MonoBehaviour
    {
        private const float CardWidthLimit = 520f;
        private const float CardHeight = 118f;
        private const float CardGap = 8f;
        private const float CardAnchorGap = 10f;
        private const float ScreenMargin = 12f;
        private const float StatusPanelWidth = 340f;

        [SerializeField] private MenuDetectionPipeline pipeline;
        [SerializeField] private FoodCatalog catalog;

        private IReadOnlyList<FoodMatch> stableMatches = new List<FoodMatch>();
        private IReadOnlyList<FoodMatch> candidateMatches = new List<FoodMatch>();
        private IReadOnlyList<MenuViewer.Ocr.RecognizedTextLine> rawLines = new List<MenuViewer.Ocr.RecognizedTextLine>();
        private GUIStyle badgeStyle;
        private GUIStyle badgeTitleStyle;
        private GUIStyle chipStyle;
        private GUIStyle smallTextStyle;
        private GUIStyle panelStyle;
        private GUIStyle panelTextStyle;
        private GUIStyle panelTitleStyle;
        private GUIStyle panelToggleStyle;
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
                pipeline.CandidateMatchesUpdated -= HandleCandidateMatchesUpdated;
                pipeline.StableMatchesUpdated -= HandleStableMatchesUpdated;
                pipeline.RawLinesUpdated -= HandleRawLinesUpdated;
            }

            pipeline = detectionPipeline;
            var pipelineCatalog = detectionPipeline != null ? detectionPipeline.Catalog : null;
            catalog = foodCatalog != null ? foodCatalog : pipelineCatalog != null ? pipelineCatalog : DemoFoodCatalogFactory.CreateCatalog();

            if (pipeline != null)
            {
                stableMatches = pipeline.CurrentStableMatches;
                candidateMatches = pipeline.CurrentCandidateMatches;
                rawLines = pipeline.CurrentRawLines;
                pipeline.CandidateMatchesUpdated += HandleCandidateMatchesUpdated;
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
                pipeline.CandidateMatchesUpdated -= HandleCandidateMatchesUpdated;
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

            var displayMatches = BuildDisplayMatches();
            DrawMatchOutlines(displayMatches);
            DrawReadableCards(displayMatches);
        }

        private IReadOnlyList<FoodMatch> BuildDisplayMatches()
        {
            var displayMatches = new List<FoodMatch>();
            var seen = new HashSet<string>();

            AddMatches(stableMatches, displayMatches, seen);
            AddMatches(candidateMatches, displayMatches, seen);
            return displayMatches;
        }

        private static void AddMatches(IReadOnlyList<FoodMatch> source, List<FoodMatch> destination, HashSet<string> seen)
        {
            if (source == null)
            {
                return;
            }

            foreach (var match in source)
            {
                if (string.IsNullOrWhiteSpace(match.itemId) || seen.Contains(match.itemId))
                {
                    continue;
                }

                destination.Add(match);
                seen.Add(match.itemId);
            }
        }

        private void DrawToggles()
        {
            var panelHeight = ShowDebugBoxes ? 270f : 220f;
            var panelX = Mathf.Max(ScreenMargin, Screen.width - StatusPanelWidth - ScreenMargin);
            GUILayout.BeginArea(new Rect(panelX, ScreenMargin, StatusPanelWidth, panelHeight), panelStyle);
            GUILayout.Label("AR Menu Viewer", panelTitleStyle);
            ShowCalories = GUILayout.Toggle(ShowCalories, "Calories", panelToggleStyle);
            ShowAllergies = GUILayout.Toggle(ShowAllergies, "Allergy alerts", panelToggleStyle);
            HighlightVegetarianVegan = GUILayout.Toggle(HighlightVegetarianVegan, "Diet highlights", panelToggleStyle);
            ShowDebugBoxes = GUILayout.Toggle(ShowDebugBoxes, "OCR boxes", panelToggleStyle);
            DrawOcrStatus();
            GUILayout.EndArea();
        }

        private void DrawOcrStatus()
        {
            if (pipeline == null)
            {
                GUILayout.Label("OCR: waiting for pipeline", panelTextStyle);
                return;
            }

            var status = pipeline.CurrentOcrStatus;
            var lineCount = rawLines?.Count ?? 0;
            var knownCount = candidateMatches?.Count ?? 0;
            var stableCount = stableMatches?.Count ?? 0;
            var activeCatalog = catalog != null ? catalog : pipeline.Catalog;
            var catalogCount = activeCatalog?.Items?.Count ?? 0;
            GUILayout.Label($"OCR {lineCount} | known {knownCount} | pinned {stableCount} | catalog {catalogCount}", panelTextStyle);
            GUILayout.Label($"frame {status.frameId} | rotation {status.rotationDegrees} | attempts {status.attemptCount}", panelTextStyle);

            if (status.HasError)
            {
                GUILayout.Label(status.errorMessage, panelTextStyle);
            }

            if (rawLines == null || rawLines.Count == 0)
            {
                GUILayout.Label("raw: no text yet", panelTextStyle);
                return;
            }

            var limit = Mathf.Min(4, rawLines.Count);
            for (var index = 0; index < limit; index++)
            {
                GUILayout.Label("raw: " + Trim(rawLines[index].text, 34), panelTextStyle);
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

        private void DrawMatchOutlines(IReadOnlyList<FoodMatch> displayMatches)
        {
            if (displayMatches == null)
            {
                return;
            }

            foreach (var match in displayMatches)
            {
                var sourceRect = NormalizedToScreenRect(match.normalizedRect);
                var alpha = Mathf.Clamp01(match.visibleAlpha <= 0f ? 1f : match.visibleAlpha);
                DrawOutline(sourceRect, new Color(1f, 0.9f, 0.1f, alpha), ShowDebugBoxes ? 2.5f : 1.5f);
            }
        }

        private void DrawReadableCards(IReadOnlyList<FoodMatch> displayMatches)
        {
            if (displayMatches == null || displayMatches.Count == 0)
            {
                DrawNoMatchHint();
                return;
            }

            var count = Mathf.Min(3, displayMatches.Count);
            var occupiedCards = new List<Rect>();

            for (var index = 0; index < count; index++)
            {
                var cardRect = ResolveCardRect(displayMatches[index], occupiedCards);
                occupiedCards.Add(cardRect);
                DrawConnector(displayMatches[index], cardRect);
                DrawMatchCard(displayMatches[index], cardRect);
            }
        }

        private Rect ResolveCardRect(FoodMatch match, IReadOnlyList<Rect> occupiedCards)
        {
            var sourceRect = NormalizedToScreenRect(match.normalizedRect);
            var width = Mathf.Min(CardWidthLimit, Screen.width - ScreenMargin * 2f);
            var x = Mathf.Clamp(sourceRect.center.x - width * 0.5f, ScreenMargin, Screen.width - width - ScreenMargin);
            var y = sourceRect.yMax + CardAnchorGap;

            if (y + CardHeight > Screen.height - ScreenMargin)
            {
                y = sourceRect.y - CardHeight - CardAnchorGap;
            }

            var rect = new Rect(x, Mathf.Clamp(y, ScreenMargin, Screen.height - CardHeight - ScreenMargin), width, CardHeight);
            for (var attempt = 0; attempt < 4 && IntersectsAny(rect, occupiedCards); attempt++)
            {
                var nextY = rect.yMax + CardGap;
                if (nextY + CardHeight > Screen.height - ScreenMargin)
                {
                    nextY = sourceRect.y - CardHeight - CardAnchorGap - attempt * (CardHeight + CardGap);
                }

                rect.y = Mathf.Clamp(nextY, ScreenMargin, Screen.height - CardHeight - ScreenMargin);
            }

            return rect;
        }

        private static bool IntersectsAny(Rect rect, IReadOnlyList<Rect> others)
        {
            if (others == null)
            {
                return false;
            }

            foreach (var other in others)
            {
                if (rect.Overlaps(other))
                {
                    return true;
                }
            }

            return false;
        }

        private void DrawConnector(FoodMatch match, Rect cardRect)
        {
            var sourceRect = NormalizedToScreenRect(match.normalizedRect);
            if (sourceRect.yMax > cardRect.y)
            {
                return;
            }

            var alpha = Mathf.Clamp01(match.visibleAlpha <= 0f ? 1f : match.visibleAlpha);
            var x = Mathf.Clamp(sourceRect.center.x, cardRect.x + 12f, cardRect.xMax - 12f);
            var previousColor = GUI.color;
            GUI.color = new Color(1f, 0.9f, 0.1f, 0.7f * alpha);
            GUI.DrawTexture(new Rect(x - 1f, sourceRect.yMax, 2f, Mathf.Max(0f, cardRect.y - sourceRect.yMax)), pixelTexture);
            GUI.color = previousColor;
        }

        private void DrawNoMatchHint()
        {
            if (!ShowDebugBoxes || rawLines == null || rawLines.Count == 0)
            {
                return;
            }

            var width = Mathf.Min(CardWidthLimit, Screen.width - 24f);
            var rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 72f, width, 52f);
            DrawFadedBox(rect, "OCR sees text, but no demo catalog dish matched yet.", 0.85f, new Color(0.08f, 0.08f, 0.08f, 0.9f), badgeStyle);
        }

        private void DrawMatchCard(FoodMatch match, Rect cardRect)
        {
            var alpha = Mathf.Clamp01(match.visibleAlpha <= 0f ? 1f : match.visibleAlpha);

            if (catalog == null || !catalog.TryGetItem(match.itemId, out var item))
            {
                DrawFadedBox(cardRect, FormatBadgeText(match), alpha, GetBadgeColor(match), badgeStyle);
                return;
            }

            var previousColor = GUI.backgroundColor;
            var previousGuiColor = GUI.color;
            GUI.backgroundColor = WithAlpha(GetBadgeColor(match), 0.94f * alpha);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Box(cardRect, GUIContent.none, badgeStyle);

            var thumbnailRect = new Rect(cardRect.x + 12f, cardRect.y + 14f, 42f, 42f);
            GUI.DrawTexture(thumbnailRect, GetPlaceholderTexture(item), ScaleMode.StretchToFill);
            GUI.Label(new Rect(cardRect.x + 66f, cardRect.y + 10f, cardRect.width - 78f, 28f), item.DisplayName, badgeTitleStyle);

            var y = cardRect.y + 40f;
            if (ShowCalories && item.CaloriesKcal > 0)
            {
                GUI.Label(new Rect(cardRect.x + 66f, y, 170f, 20f), item.CaloriesKcal + " kcal", smallTextStyle);
                y += 18f;
            }

            if (HighlightVegetarianVegan && item.DietTags.Length > 0)
            {
                GUI.Label(new Rect(cardRect.x + 66f, y, cardRect.width - 78f, 20f), string.Join(", ", item.DietTags), smallTextStyle);
            }

            if (ShowAllergies && item.Allergens.Length > 0)
            {
                DrawAllergyChips(new Rect(cardRect.x + 12f, cardRect.yMax - 28f, cardRect.width - 24f, 20f), item.Allergens, alpha);
            }

            GUI.backgroundColor = previousColor;
            GUI.color = previousGuiColor;

            if (!match.isStable)
            {
                var pillRect = new Rect(cardRect.xMax - 82f, cardRect.y + 12f, 68f, 22f);
                DrawFadedBox(pillRect, "MATCH", 0.78f, new Color(0.08f, 0.08f, 0.08f, 0.9f), chipStyle);
            }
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
            this.stableMatches = stableMatches;
        }

        private void HandleCandidateMatchesUpdated(IReadOnlyList<FoodMatch> matches)
        {
            candidateMatches = matches;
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
                fontSize = 19,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.black }
            };

            smallTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 14,
                wordWrap = true,
                normal = { textColor = Color.black }
            };

            panelTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 13,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            panelTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            panelToggleStyle = new GUIStyle(GUI.skin.toggle)
            {
                fontSize = 13,
                normal = { textColor = Color.white },
                onNormal = { textColor = Color.white },
                hover = { textColor = Color.white },
                onHover = { textColor = Color.white },
                active = { textColor = Color.white },
                onActive = { textColor = Color.white },
                focused = { textColor = Color.white },
                onFocused = { textColor = Color.white }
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
