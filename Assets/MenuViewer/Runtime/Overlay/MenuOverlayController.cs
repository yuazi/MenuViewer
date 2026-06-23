using System;
using System.Collections.Generic;
using System.Text;
using MenuViewer.AR;
using MenuViewer.Food;
using MenuViewer.Ocr;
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

        private const float LowConfidenceThreshold = 0.55f;

        [SerializeField] private MenuDetectionPipeline pipeline;
        [SerializeField] private FoodCatalog catalog;
        [SerializeField] private MenuTapSelectionController tapController;
        [SerializeField] private AllergenPickerOverlay allergenPicker;
        [SerializeField] private ArFoodAnchorPresenter foodAnchorPresenter;
        [SerializeField] private ArPlaneVisualizationController planeVisualizationController;
        [SerializeField] private ArSurfacePlacementController surfacePlacementController;

        private IReadOnlyList<FoodMatch> stableMatches = new List<FoodMatch>();
        private IReadOnlyList<FoodMatch> candidateMatches = new List<FoodMatch>();
        private IReadOnlyList<MenuViewer.Ocr.RecognizedTextLine> rawLines = new List<MenuViewer.Ocr.RecognizedTextLine>();
        private MenuTapSelectionController.TapSelection? currentSelection;
        private UserAllergenProfile myAllergens;
        private bool panelExpanded;
        private GUIStyle badgeStyle;
        private GUIStyle badgeTitleStyle;
        private GUIStyle chipStyle;
        private GUIStyle smallTextStyle;
        private GUIStyle panelStyle;
        private GUIStyle panelTextStyle;
        private GUIStyle panelTitleStyle;
        private GUIStyle panelToggleStyle;
        private GUIStyle panelButtonStyle;
        private GUIStyle iconButtonStyle;
        private Texture2D pixelTexture;
        private readonly Dictionary<string, Texture2D> placeholderTextures = new Dictionary<string, Texture2D>();
        // Pixel-space (GUI top-left origin) rects of interactive controls drawn last repaint.
        private readonly List<Rect> blockingUiRects = new List<Rect>();

        public bool ShowCalories { get; set; } = true;
        public bool ShowAllergies { get; set; } = true;
        public bool HighlightVegetarianVegan { get; set; } = true;
        public bool ShowDebugBoxes { get; set; }
        public bool ShowArPlanes { get; set; } = true;

        public UserAllergenProfile MyAllergens => myAllergens;

        public void Configure(
            MenuDetectionPipeline detectionPipeline,
            FoodCatalog foodCatalog,
            MenuTapSelectionController tapSelectionController = null,
            UserAllergenProfile allergenProfile = null,
            AllergenPickerOverlay picker = null,
            ArFoodAnchorPresenter anchorPresenter = null,
            ArPlaneVisualizationController planeVisualizer = null,
            ArSurfacePlacementController surfaceController = null)
        {
            if (pipeline != null)
            {
                pipeline.CandidateMatchesUpdated -= HandleCandidateMatchesUpdated;
                pipeline.StableMatchesUpdated -= HandleStableMatchesUpdated;
                pipeline.RawLinesUpdated -= HandleRawLinesUpdated;
            }

            if (tapController != null)
            {
                tapController.SelectionChanged -= HandleSelectionChanged;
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

            tapController = tapSelectionController;
            if (tapController != null)
            {
                currentSelection = tapController.Current;
                tapController.SelectionChanged += HandleSelectionChanged;
            }
            else
            {
                currentSelection = null;
            }

            myAllergens = allergenProfile ?? new UserAllergenProfile();
            allergenPicker = picker;
            foodAnchorPresenter = anchorPresenter;
            planeVisualizationController = planeVisualizer;
            surfacePlacementController = surfaceController;
            ApplyPlaneVisibilityAll();
        }

        // Restores the first-launch experience for live demos: clears the saved allergen
        // profile and first-launch flag, removes any AR placement/pending selection, and
        // reopens the onboarding allergen picker exactly as on a fresh install.
        public void ResetForDemo()
        {
            myAllergens?.ResetFirstLaunch();

            if (foodAnchorPresenter != null)
            {
                foodAnchorPresenter.ClearPending();
                foodAnchorPresenter.ClearPlacement();
            }

            tapController?.Clear();
            panelExpanded = false;
            allergenPicker?.ShowFirstLaunch();
        }

        private void ApplyPlaneVisibilityAll()
        {
            if (planeVisualizationController != null)
            {
                planeVisualizationController.ShowPlanes = ShowArPlanes;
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

            if (tapController != null)
            {
                tapController.SelectionChanged -= HandleSelectionChanged;
            }

            foreach (var texture in placeholderTextures.Values)
            {
                if (texture != null)
                {
                    Destroy(texture);
                }
            }
        }

        // Used by the tap controllers (which react on mouse-down, before IMGUI sees the
        // mouse-up) to keep taps on overlay controls from selecting lines or placing models.
        public bool IsGuiPointOverUi(Vector2 guiPoint)
        {
            foreach (var rect in blockingUiRects)
            {
                if (rect.Contains(guiPoint))
                {
                    return true;
                }
            }

            return false;
        }

        private void RegisterBlockingRect(Rect rect, float scale = 1f)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            blockingUiRects.Add(new Rect(
                rect.x * scale,
                rect.y * scale,
                rect.width * scale,
                rect.height * scale));
        }

        private void OnGUI()
        {
            EnsureStyles();
            if (Event.current.type == EventType.Repaint)
            {
                blockingUiRects.Clear();
            }
            if (allergenPicker != null && allergenPicker.IsVisible) return;
            DrawTogglePanel();
            DrawTappableHints();
            DrawSelectionCard();
            DrawTapPrompt();
            DrawPendingPlacementHint();
            DrawClearPlacementButton();
        }

        private void DrawPendingPlacementHint()
        {
            if (foodAnchorPresenter == null || foodAnchorPresenter.PendingItemId == null || catalog == null)
            {
                return;
            }

            if (!catalog.TryGetItem(foodAnchorPresenter.PendingItemId, out var item))
            {
                return;
            }

            var scale = UiScale;
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            // Screen.safeArea uses bottom-left origin; OnGUI uses top-left. yMin = bottom inset height.
            var safe = Screen.safeArea;
            var logicalW = Screen.width / scale;
            var bottomInsetGui = safe.yMin / scale;

            const float hintWidth = 320f;
            const float hintHeight = 44f;
            var hintY = (Screen.height / scale) - bottomInsetGui - hintHeight - ScreenMargin;
            var rect = new Rect((logicalW - hintWidth) * 0.5f, hintY, hintWidth, hintHeight);

            // Plane detection only starts once the user presses "Scan table" — pressing it while
            // still looking at the menu would let ARKit fold the menu sheet into the table plane.
            // So until armed, show a prompt to move the camera over the table first instead of
            // the usual surface-tracking status.
            if (!foodAnchorPresenter.IsScanArmed)
            {
                DrawFadedBox(
                    rect,
                    $"Point the camera at the table for {item.DisplayName}.",
                    0.9f,
                    new Color(0.05f, 0.4f, 0.7f, 0.95f),
                    badgeStyle);
                RegisterBlockingRect(rect, scale);

                var scanRect = new Rect(rect.xMax + 8f, rect.y, 96f, hintHeight);
                DrawFadedBox(scanRect, string.Empty, 0.9f, new Color(0.12f, 0.55f, 0.2f, 0.95f), badgeStyle);
                if (GUI.Button(scanRect, "Scan table", panelButtonStyle))
                {
                    foodAnchorPresenter.BeginSurfaceScan();
                }
                RegisterBlockingRect(scanRect, scale);

                var cancelRectBeforeScan = new Rect(scanRect.xMax + 8f, rect.y, 76f, hintHeight);
                DrawFadedBox(cancelRectBeforeScan, string.Empty, 0.9f, new Color(0.45f, 0.1f, 0.1f, 0.95f), badgeStyle);
                if (GUI.Button(cancelRectBeforeScan, "Cancel", panelButtonStyle))
                {
                    foodAnchorPresenter.ClearPending();
                }
                RegisterBlockingRect(cancelRectBeforeScan, scale);

                GUI.matrix = prevMatrix;
                return;
            }

            var planeStatus = planeVisualizationController != null
                ? planeVisualizationController.CurrentStatus
                : ArPlaneDetectionStatus.NoPlaneFound;
            var message = ResolvePendingPlacementMessage(
                foodAnchorPresenter.LastPlacementAttemptMissed,
                item.DisplayName,
                planeStatus,
                surfacePlacementController != null
                    ? surfacePlacementController.CurrentState.status
                    : ArSurfaceTrackingStatus.Unavailable);
            DrawFadedBox(rect, message, 0.9f, new Color(0.05f, 0.4f, 0.7f, 0.95f), badgeStyle);
            RegisterBlockingRect(rect, scale);

            var cancelRect = new Rect(rect.xMax + 8f, rect.y, 76f, hintHeight);
            DrawFadedBox(cancelRect, string.Empty, 0.9f, new Color(0.45f, 0.1f, 0.1f, 0.95f), badgeStyle);
            if (GUI.Button(cancelRect, "Cancel", panelButtonStyle))
            {
                foodAnchorPresenter.ClearPending();
            }
            RegisterBlockingRect(cancelRect, scale);

            GUI.matrix = prevMatrix;
        }

        private static string ResolvePendingPlacementMessage(
            bool lastPlacementAttemptMissed,
            string itemName,
            ArPlaneDetectionStatus planeStatus,
            ArSurfaceTrackingStatus surfaceStatus)
        {
            if (surfaceStatus == ArSurfaceTrackingStatus.Ready)
            {
                return $"Tap to place {itemName}";
            }

            if (lastPlacementAttemptMissed)
            {
                return "Move slowly until the preview turns green.";
            }

            if (surfaceStatus == ArSurfaceTrackingStatus.Preview)
            {
                return "Hold steady while the surface locks.";
            }

            if (planeStatus == ArPlaneDetectionStatus.NoPlaneFound)
            {
                return "Move slowly over the table.";
            }

            if (planeStatus == ArPlaneDetectionStatus.PlaneReady)
            {
                return "Hold steady while the surface locks.";
            }

            return "Move slowly over the table.";
        }

        private void DrawClearPlacementButton()
        {
            if (foodAnchorPresenter == null || !foodAnchorPresenter.HasPlacement)
            {
                return;
            }

            var scale = UiScale;
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var safe = Screen.safeArea;
            var leftX = safe.xMin / scale + ScreenMargin;
            var topY = (Screen.height - safe.yMax) / scale + ScreenMargin;

            const float buttonWidth = 168f;
            const float buttonHeight = 38f;
            var rect = new Rect(leftX, topY, buttonWidth, buttonHeight);

            DrawFadedBox(rect, string.Empty, 0.92f, new Color(0.6f, 0.12f, 0.12f, 0.95f), badgeStyle);
            if (GUI.Button(rect, "Clear placement", panelButtonStyle))
            {
                foodAnchorPresenter.ClearPlacement();
            }
            RegisterBlockingRect(rect, scale);

            GUI.matrix = prevMatrix;
        }

        private static float UiScale =>
            Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 700f, 1f, 2.2f);

        private void DrawTogglePanel()
        {
            var scale = UiScale;
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var logicalW = Screen.width / scale;
            var safe = Screen.safeArea;
            var topY = (Screen.height - safe.yMax) / scale + ScreenMargin;
            var rightX = (Screen.width - safe.xMax) / scale + ScreenMargin;
            var iconSize = 48f;

            if (!panelExpanded)
            {
                var iconRect = new Rect(logicalW - iconSize - rightX, topY, iconSize, iconSize);
                DrawIconButtonBackground(iconRect);
                if (GUI.Button(iconRect, GUIContent.none, iconButtonStyle))
                {
                    panelExpanded = true;
                }
                DrawHamburgerGlyph(iconRect);
                RegisterBlockingRect(iconRect, scale);
                GUI.matrix = prevMatrix;
                return;
            }

            var panelWidth = Mathf.Min(StatusPanelWidth, logicalW - rightX * 2f);
            var panelHeight = ShowDebugBoxes ? 406f : 314f;
            var panelX = logicalW - panelWidth - rightX;
            RegisterBlockingRect(new Rect(panelX, topY, panelWidth, panelHeight), scale);
            GUILayout.BeginArea(new Rect(panelX, topY, panelWidth, panelHeight), panelStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label("AR Menu Viewer", panelTitleStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("X", iconButtonStyle, GUILayout.Width(28f), GUILayout.Height(24f)))
            {
                panelExpanded = false;
            }
            GUILayout.EndHorizontal();

            ShowCalories = GUILayout.Toggle(ShowCalories, "Calories", panelToggleStyle);
            ShowAllergies = GUILayout.Toggle(ShowAllergies, "Allergy alerts", panelToggleStyle);
            HighlightVegetarianVegan = GUILayout.Toggle(HighlightVegetarianVegan, "Diet highlights", panelToggleStyle);
            ShowDebugBoxes = GUILayout.Toggle(ShowDebugBoxes, "OCR boxes", panelToggleStyle);

            var newShowArPlanes = GUILayout.Toggle(ShowArPlanes, "AR planes", panelToggleStyle);
            if (newShowArPlanes != ShowArPlanes)
            {
                ShowArPlanes = newShowArPlanes;
                ApplyPlaneVisibilityAll();
            }
            DrawArPlaneStatusLine();

            GUILayout.Space(6f);
            if (GUILayout.Button("Edit allergens", panelButtonStyle, GUILayout.Height(28f)) && allergenPicker != null)
            {
                allergenPicker.Show();
            }

            if (GUILayout.Button("Reset demo (first launch)", panelButtonStyle, GUILayout.Height(28f)))
            {
                ResetForDemo();
            }

            if (ShowDebugBoxes)
            {
                DrawOcrStatus();
            }
            GUILayout.EndArea();

            GUI.matrix = prevMatrix;
        }

        private void DrawArPlaneStatusLine()
        {
            if (planeVisualizationController == null && surfacePlacementController == null)
            {
                return;
            }

            var text = foodAnchorPresenter == null
                || (foodAnchorPresenter.PendingItemId == null && !foodAnchorPresenter.HasPlacement)
                    ? "AR plane: select item first"
                    : surfacePlacementController != null
                        ? FormatArSurfaceStatus(surfacePlacementController.CurrentState)
                        : FormatArPlaneStatus(
                            planeVisualizationController.CurrentStatus,
                            planeVisualizationController.PlaneCount);

            if (!ShowArPlanes)
            {
                text += " (plane overlays hidden)";
            }

            GUILayout.Label(text, panelTextStyle);
        }

        private static string FormatArSurfaceStatus(ArSurfacePlacementState state)
        {
            switch (state.status)
            {
                case ArSurfaceTrackingStatus.Locked:
                    return "AR surface: placement active";

                case ArSurfaceTrackingStatus.Ready:
                    return $"AR surface: ready ({state.confidence:0.00})";

                case ArSurfaceTrackingStatus.Preview:
                    return $"AR surface: hold steady ({state.confidence:0.00})";

                case ArSurfaceTrackingStatus.Scanning:
                    return "AR surface: scanning";

                default:
                    return "AR surface: unavailable";
            }
        }

        private static string FormatArPlaneStatus(
            ArPlaneDetectionStatus status,
            int planeCount)
        {
            switch (status)
            {
                case ArPlaneDetectionStatus.PlacementActive:
                    return "AR plane: placement active";

                case ArPlaneDetectionStatus.PlaneReady:
                    return $"AR plane: ready ({planeCount})";

                default:
                    return "AR plane: scan stable surface";
            }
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

        private void DrawTappableHints()
        {
            if (rawLines == null) return;
            var activeCatalog = catalog != null ? catalog : (pipeline != null ? pipeline.Catalog : null);
            if (activeCatalog == null) return;

            var status = pipeline != null ? pipeline.CurrentOcrStatus : default;
            var alphaBoost = ShowDebugBoxes ? 1f : 0.85f;
            var redColor = new Color(0.95f, 0.2f, 0.2f, alphaBoost);
            var greenColor = new Color(0.25f, 0.85f, 0.35f, alphaBoost);
            var orangeColor = new Color(1f, 0.6f, 0.1f, alphaBoost);

            foreach (var line in rawLines)
            {
                var screenRect = NormalizedToScreenRect(line.normalizedRect, status);
                if (TryFindCandidateMatch(line, out var candidate)
                    && activeCatalog.TryGetItem(candidate.itemId, out var item))
                {
                    var dangerous = item.Allergens.Length > 0 && myAllergens != null && myAllergens.HasAnyOf(item.Allergens);
                    DrawOutline(screenRect, dangerous ? redColor : greenColor, dangerous ? 2.5f : 1.8f);
                    continue;
                }

                if (FoodMatcher.TryMatchOne(line, activeCatalog, LowConfidenceThreshold, out _))
                {
                    DrawOutline(screenRect, orangeColor, 1.5f);
                }
            }
        }

        private bool TryFindCandidateMatch(MenuViewer.Ocr.RecognizedTextLine line, out FoodMatch match)
        {
            if (candidateMatches != null)
            {
                foreach (var candidate in candidateMatches)
                {
                    if (string.Equals(candidate.sourceText, line.text, StringComparison.Ordinal))
                    {
                        match = candidate;
                        return true;
                    }
                }
            }
            match = default;
            return false;
        }

        private void DrawSelectionCard()
        {
            if (!currentSelection.HasValue)
            {
                return;
            }

            var selection = currentSelection.Value;
            var status = pipeline != null ? pipeline.CurrentOcrStatus : default;
            var sourceRect = NormalizedToScreenRect(selection.match.normalizedRect, status);
            DrawOutline(sourceRect, new Color(1f, 0.9f, 0.1f, 1f), 2.5f);

            var cardRect = ResolveCardRect(selection.match, Array.Empty<Rect>());
            DrawConnector(selection.match, cardRect);

            if (selection.hasItem)
            {
                var displayMatch = selection.match;
                displayMatch.isStable = true;
                DrawMatchCard(displayMatch, cardRect);

                if (selection.isLowConfidence)
                {
                    var pillRect = new Rect(cardRect.xMax - 116f, cardRect.y + 12f, 80f, 22f);
                    DrawFadedBox(pillRect, "BEST GUESS", 0.85f, new Color(0.7f, 0.4f, 0.05f, 0.95f), chipStyle);
                }
            }
            else
            {
                DrawNoInfoCard(cardRect, selection.match.sourceText);
            }

            var closeRect = new Rect(cardRect.xMax - 30f, cardRect.y + 6f, 24f, 24f);
            if (GUI.Button(closeRect, "×", chipStyle) && tapController != null)
            {
                tapController.Clear();
            }

            RegisterBlockingRect(cardRect);
        }

        private void DrawNoInfoCard(Rect cardRect, string sourceText)
        {
            DrawFadedBox(cardRect, string.Empty, 1f, new Color(0.18f, 0.18f, 0.18f, 0.94f), badgeStyle);
            GUI.Label(new Rect(cardRect.x + 16f, cardRect.y + 12f, cardRect.width - 48f, 24f), Trim(sourceText, 48), panelTitleStyle);
            GUI.Label(new Rect(cardRect.x + 16f, cardRect.y + 44f, cardRect.width - 32f, 24f), "No catalog info for this item.", panelTextStyle);
        }

        private void DrawTapPrompt()
        {
            if (currentSelection.HasValue || rawLines == null || rawLines.Count == 0)
            {
                return;
            }

            var width = Mathf.Min(CardWidthLimit, Screen.width - 24f);
            var rect = new Rect((Screen.width - width) * 0.5f, Screen.height - 64f, width, 44f);
            DrawFadedBox(rect, "Tap a menu item to see calories and info.", 0.85f, new Color(0.08f, 0.08f, 0.08f, 0.85f), badgeStyle);
        }

        private Rect ResolveCardRect(FoodMatch match, IReadOnlyList<Rect> occupiedCards)
        {
            var status = pipeline != null ? pipeline.CurrentOcrStatus : default;
            var sourceRect = NormalizedToScreenRect(match.normalizedRect, status);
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
            var status = pipeline != null ? pipeline.CurrentOcrStatus : default;
            var sourceRect = NormalizedToScreenRect(match.normalizedRect, status);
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
            var hasMyAllergen = ShowAllergies && item.Allergens.Length > 0 && myAllergens != null && myAllergens.HasAnyOf(item.Allergens);
            GUI.backgroundColor = WithAlpha(GetBadgeColor(match), 0.94f * alpha);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Box(cardRect, GUIContent.none, badgeStyle);

            if (hasMyAllergen)
                DrawOutline(cardRect, new Color(0.9f, 0.1f, 0.1f, 1f), 4f);

            var thumbnailRect = new Rect(cardRect.x + 12f, cardRect.y + 14f, 42f, 42f);
            GUI.DrawTexture(thumbnailRect, GetPlaceholderTexture(item), ScaleMode.StretchToFill);

            var titleX = cardRect.x + 66f;
            var titleLabel = hasMyAllergen ? "⚠ " + item.DisplayName : item.DisplayName;
            GUI.Label(new Rect(titleX, cardRect.y + 10f, cardRect.width - 78f, 28f), titleLabel, badgeTitleStyle);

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
                var isMyAllergen = myAllergens != null && myAllergens.Contains(allergen);
                var chipColor = isMyAllergen ? new Color(0.85f, 0.1f, 0.1f, 0.95f) : AllergyColor(allergen);
                var label = isMyAllergen ? "! " + code : code;
                var width = Mathf.Max(34f, chipStyle.CalcSize(new GUIContent(label)).x + 14f);
                var chipRect = new Rect(x, rect.y, width, rect.height);
                var previousColor = GUI.backgroundColor;
                var previousGuiColor = GUI.color;
                GUI.backgroundColor = WithAlpha(chipColor, 0.9f * alpha);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Box(chipRect, label, chipStyle);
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

        private void HandleSelectionChanged(MenuTapSelectionController.TapSelection? selection)
        {
            currentSelection = selection;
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

            panelButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold
            };

            iconButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            pixelTexture = new Texture2D(1, 1);
            pixelTexture.SetPixel(0, 0, Color.white);
            pixelTexture.Apply();
        }

        private void DrawHamburgerGlyph(Rect buttonRect)
        {
            var prev = GUI.color;
            GUI.color = Color.white;
            var barWidth = buttonRect.width * 0.55f;
            var barHeight = Mathf.Max(3f, buttonRect.height * 0.08f);
            var x = buttonRect.x + (buttonRect.width - barWidth) * 0.5f;
            var centerY = buttonRect.y + buttonRect.height * 0.5f;
            var gap = buttonRect.height * 0.22f;
            GUI.DrawTexture(new Rect(x, centerY - gap - barHeight * 0.5f, barWidth, barHeight), pixelTexture);
            GUI.DrawTexture(new Rect(x, centerY - barHeight * 0.5f, barWidth, barHeight), pixelTexture);
            GUI.DrawTexture(new Rect(x, centerY + gap - barHeight * 0.5f, barWidth, barHeight), pixelTexture);
            GUI.color = prev;
        }

        private void DrawIconButtonBackground(Rect rect)
        {
            var prev = GUI.color;
            GUI.color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
            GUI.DrawTexture(rect, pixelTexture);
            GUI.color = prev;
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

        private static Rect NormalizedToScreenRect(Rect normalized, OcrRecognitionResult status)
        {
            return OcrScreenRectMapper.NormalizedToScreenRect(normalized, Screen.width, Screen.height, status);
        }

        private Texture2D GetPlaceholderTexture(FoodItemDefinition item)
        {
            if (placeholderTextures.TryGetValue(item.Id, out var texture) && texture != null)
            {
                return texture;
            }

            texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, ProceduralFoodModelFactory.ColorFromId(item.Id));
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
