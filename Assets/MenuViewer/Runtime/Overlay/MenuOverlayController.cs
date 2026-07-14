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
        private const float CardHeight = 164f;
        private const float CardAnchorGap = 10f;
        private const float ScreenMargin = 12f;
        private const float StatusPanelWidth = 340f;
        private const float CartChipHeight = 48f;
        private const float CartChipGap = 8f;
        private const float CartRemoveWidth = 44f;
        private const float LowConfidenceThreshold = 0.55f;
        private const float OutlineTextGap = 5f;
        private const float GuideHeight = 116f;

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
        private ShoppingCart cart;
        private FirstUseGuide firstUseGuide;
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
        private GUIStyle cartChipButtonStyle;
        private GUIStyle guideTitleStyle;
        private GUIStyle guideBodyStyle;
        private GUIStyle guideButtonStyle;
        private Texture2D pixelTexture;
        private readonly Dictionary<string, Texture2D> placeholderTextures = new Dictionary<string, Texture2D>();
        // Pixel-space (GUI top-left origin) rects of interactive controls drawn last repaint.
        private readonly List<Rect> blockingUiRects = new List<Rect>();
        // Per-OCR-update memo of the low-confidence tappable check (see IsLowConfidenceTappable).
        private readonly Dictionary<string, bool> lowConfidenceLineCache = new Dictionary<string, bool>(StringComparer.Ordinal);

        public bool ShowCalories { get; set; } = true;
        public bool ShowAllergies { get; set; } = true;
        public bool HighlightVegetarianVegan { get; set; } = true;
        public bool ShowDebugBoxes { get; set; }
        public bool ShowArPlanes { get; set; } = true;
        public FirstUseGuideStep CurrentGuideStep =>
            firstUseGuide != null ? firstUseGuide.CurrentStep : FirstUseGuideStep.ScanMenu;
        public bool IsGuideVisible => firstUseGuide != null && firstUseGuide.IsVisible;

        public void Configure(
            MenuDetectionPipeline detectionPipeline,
            FoodCatalog foodCatalog,
            MenuTapSelectionController tapSelectionController = null,
            UserAllergenProfile allergenProfile = null,
            AllergenPickerOverlay picker = null,
            ArFoodAnchorPresenter anchorPresenter = null,
            ArPlaneVisualizationController planeVisualizer = null,
            ArSurfacePlacementController surfaceController = null,
            ShoppingCart shoppingCart = null)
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
            cart = shoppingCart;
            firstUseGuide = new FirstUseGuide();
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

            cart?.Clear();
            tapController?.Clear();
            firstUseGuide?.Reset();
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
            UpdateFirstUseGuide();
            DrawTogglePanel();
            DrawTappableHints();
            DrawSelectionCard();
            DrawTapPrompt();
            DrawPendingPlacementHint();
            DrawCartBar();
            DrawClearPlacementButton();
            DrawFirstUseGuide();
        }

        private void UpdateFirstUseGuide()
        {
            firstUseGuide?.Observe(
                candidateMatches != null && candidateMatches.Count > 0,
                currentSelection.HasValue && currentSelection.Value.hasItem,
                cart != null && cart.Count > 0,
                foodAnchorPresenter != null && foodAnchorPresenter.PendingItemId != null,
                foodAnchorPresenter != null && foodAnchorPresenter.HasPlacement);
        }

        private void DrawFirstUseGuide()
        {
            if (firstUseGuide == null || !firstUseGuide.IsVisible || panelExpanded)
            {
                return;
            }

            ResolveGuideCopy(firstUseGuide.CurrentStep, out var title, out var body);

            var scale = UiScale;
            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var safe = Screen.safeArea;
            var logicalWidth = Screen.width / scale;
            var topInset = (Screen.height - safe.yMax) / scale;
            var width = Mathf.Min(460f, logicalWidth - ScreenMargin * 2f);
            var rect = new Rect(
                (logicalWidth - width) * 0.5f,
                topInset + 64f,
                width,
                GuideHeight);

            DrawFadedBox(rect, string.Empty, 1f, new Color(0.07f, 0.08f, 0.1f, 0.96f), badgeStyle);
            var previousColor = GUI.color;
            GUI.color = new Color(1f, 0.76f, 0.12f, 1f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 5f, rect.height), pixelTexture);
            GUI.color = previousColor;

            var buttonLabel = firstUseGuide.CurrentStep == FirstUseGuideStep.Success ? "Got it" : "Skip";
            const float buttonWidth = 74f;
            var buttonRect = new Rect(rect.xMax - buttonWidth - 12f, rect.y + 10f, buttonWidth, 32f);
            GUI.Label(new Rect(rect.x + 18f, rect.y + 9f, rect.width - buttonWidth - 44f, 30f), title, guideTitleStyle);
            GUI.Label(new Rect(rect.x + 18f, rect.y + 46f, rect.width - 36f, 60f), body, guideBodyStyle);
            if (GUI.Button(buttonRect, buttonLabel, guideButtonStyle))
            {
                firstUseGuide.Dismiss();
            }

            RegisterBlockingRect(rect, scale);
            GUI.matrix = previousMatrix;
        }

        private void ResolveGuideCopy(FirstUseGuideStep step, out string title, out string body)
        {
            switch (step)
            {
                case FirstUseGuideStep.TapMenuItem:
                    title = "2 / 5   TAP A DISH";
                    body = "Tap any outlined dish name to open calories, diet, and allergy details.";
                    return;

                case FirstUseGuideStep.AddToCart:
                    title = "3 / 5   ADD THE DISH";
                    body = "Review the dish card, then tap Add to cart to keep it for AR viewing.";
                    return;

                case FirstUseGuideStep.ChooseCartItem:
                    title = "4 / 5   CHOOSE FROM CART";
                    body = "Tap the dish in the bottom bar when you are ready to see it on the table.";
                    return;

                case FirstUseGuideStep.PlaceOnTable:
                    title = "5 / 5   PLACE ON TABLE";
                    body = foodAnchorPresenter != null && foodAnchorPresenter.IsScanArmed
                        ? "Move slowly over the table. When the preview turns green, tap to place the dish."
                        : "Point away from the menu at an open table, then tap Scan table below.";
                    return;

                case FirstUseGuideStep.Success:
                    title = "DISH PLACED";
                    body = "Pinch to resize, twist to rotate, or tap the model to remove it. You are ready.";
                    return;

                default:
                    title = "1 / 5   SCAN THE MENU";
                    body = "Point the camera at a printed menu and hold steady until dish names are outlined.";
                    return;
            }
        }

        // Logical-space height reserved at the bottom of the screen by the cart chip bar,
        // so the pending hint and tap prompt stack above it instead of overlapping.
        private float CartBarReservedHeight =>
            cart != null && cart.Count > 0 ? CartChipHeight + CartChipGap : 0f;

        private void DrawCartBar()
        {
            if (cart == null || cart.Count == 0 || catalog == null)
            {
                return;
            }

            var scale = UiScale;
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var safe = Screen.safeArea;
            var logicalW = Screen.width / scale;
            var bottomInsetGui = safe.yMin / scale;
            var y = (Screen.height / scale) - bottomInsetGui - CartChipHeight - ScreenMargin;

            var count = cart.Count;
            var maxChipWidth = Mathf.Min(220f, (logicalW - ScreenMargin * 2f - CartChipGap * (count - 1)) / count);
            var totalWidth = 0f;
            for (var i = 0; i < count; i++)
            {
                totalWidth += ResolveChipWidth(cart.ItemIds[i], maxChipWidth) + (i > 0 ? CartChipGap : 0f);
            }

            var x = Mathf.Max(ScreenMargin, (logicalW - totalWidth) * 0.5f);
            string removeItemId = null;
            string placeItemId = null;

            for (var i = 0; i < count; i++)
            {
                var itemId = cart.ItemIds[i];
                var chipWidth = ResolveChipWidth(itemId, maxChipWidth);
                var chipRect = new Rect(x, y, chipWidth, CartChipHeight);
                x += chipWidth + CartChipGap;

                var isPending = foodAnchorPresenter != null && foodAnchorPresenter.PendingItemId == itemId;
                var isPlaced = foodAnchorPresenter != null && foodAnchorPresenter.IsItemPlaced(itemId);

                DrawFadedBox(chipRect, string.Empty, 0.94f, new Color(0.1f, 0.1f, 0.14f, 0.95f), badgeStyle);
                if (isPending)
                {
                    DrawOutline(chipRect, new Color(0.2f, 0.62f, 1f, 1f), 3f);
                }
                else if (isPlaced)
                {
                    DrawOutline(chipRect, new Color(0.2f, 0.85f, 0.4f, 1f), 3f);
                }

                var nameRect = new Rect(chipRect.x, chipRect.y, chipRect.width - CartRemoveWidth, chipRect.height);
                var label = catalog.TryGetItem(itemId, out var item) ? item.DisplayName : itemId;
                if (GUI.Button(nameRect, Trim(label, 18), cartChipButtonStyle))
                {
                    placeItemId = itemId;
                }

                var removeRect = new Rect(nameRect.xMax, chipRect.y, CartRemoveWidth, chipRect.height);
                if (GUI.Button(removeRect, "×", iconButtonStyle))
                {
                    removeItemId = itemId;
                }

                RegisterBlockingRect(chipRect, scale);
            }

            GUI.matrix = prevMatrix;

            if (placeItemId != null && foodAnchorPresenter != null)
            {
                foodAnchorPresenter.SetPending(placeItemId);
            }

            if (removeItemId != null)
            {
                if (foodAnchorPresenter != null)
                {
                    if (foodAnchorPresenter.PendingItemId == removeItemId)
                    {
                        foodAnchorPresenter.ClearPending();
                    }

                    foodAnchorPresenter.RemovePlacement(removeItemId);
                }

                cart.Remove(removeItemId);
            }
        }

        private float ResolveChipWidth(string itemId, float maxChipWidth)
        {
            var label = catalog != null && catalog.TryGetItem(itemId, out var item) ? item.DisplayName : itemId;
            var labelWidth = cartChipButtonStyle.CalcSize(new GUIContent(Trim(label, 18))).x + 20f;
            return Mathf.Clamp(labelWidth + CartRemoveWidth, 120f, Mathf.Max(120f, maxChipWidth));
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
            var hintY = (Screen.height / scale) - bottomInsetGui - hintHeight - ScreenMargin - CartBarReservedHeight;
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

            var label = foodAnchorPresenter.PlacementCount > 1
                ? $"Clear all ({foodAnchorPresenter.PlacementCount})"
                : "Clear placement";
            DrawFadedBox(rect, string.Empty, 0.92f, new Color(0.6f, 0.12f, 0.12f, 0.95f), badgeStyle);
            if (GUI.Button(rect, label, panelButtonStyle))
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
            var panelHeight = ShowDebugBoxes ? 440f : 348f;
            var panelX = logicalW - panelWidth - rightX;
            RegisterBlockingRect(new Rect(panelX, topY, panelWidth, panelHeight), scale);
            GUILayout.BeginArea(new Rect(panelX, topY, panelWidth, panelHeight), panelStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label("VisionARy Menu", panelTitleStyle);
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

            if (GUILayout.Button("Show quick guide", panelButtonStyle, GUILayout.Height(28f)))
            {
                firstUseGuide?.Replay();
                panelExpanded = false;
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
            var alphaBoost = ShowDebugBoxes ? 1f : 0.95f;
            var redColor = new Color(0.95f, 0.2f, 0.2f, alphaBoost);
            var greenColor = new Color(0.25f, 0.85f, 0.35f, alphaBoost);
            var orangeColor = new Color(1f, 0.6f, 0.1f, alphaBoost);

            // Outline thickness is in raw screen pixels (the rects hug actual screen
            // pixels, not UiScale logical space), so scale it by UiScale or the lines
            // become hairlines on high-DPI phones.
            var ui = UiScale;
            foreach (var line in rawLines)
            {
                var screenRect = NormalizedToScreenRect(line.normalizedRect, status);
                if (TryFindCandidateMatch(line, out var candidate)
                    && activeCatalog.TryGetItem(candidate.itemId, out var item))
                {
                    var dangerous = item.Allergens.Length > 0 && myAllergens != null && myAllergens.HasAnyOf(item.Allergens);
                    var thickness = (dangerous ? 4f : 3f) * ui;
                    DrawOutline(Expand(screenRect, thickness + OutlineTextGap * ui), dangerous ? redColor : greenColor, thickness);
                    continue;
                }

                if (IsLowConfidenceTappable(line, activeCatalog))
                {
                    var thickness = 2.2f * ui;
                    DrawOutline(Expand(screenRect, thickness + OutlineTextGap * ui), orangeColor, thickness);
                }
            }
        }

        // Fuzzy matching is expensive and OnGUI runs several times per frame, while the
        // OCR lines only change ~2x/second — memoize per line text until the next update.
        private bool IsLowConfidenceTappable(MenuViewer.Ocr.RecognizedTextLine line, FoodCatalog activeCatalog)
        {
            if (lowConfidenceLineCache.TryGetValue(line.text, out var tappable))
            {
                return tappable;
            }

            tappable = FoodMatcher.TryMatchOne(line, activeCatalog, LowConfidenceThreshold, out _);
            lowConfidenceLineCache[line.text] = tappable;
            return tappable;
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
            var sourceRectScreen = NormalizedToScreenRect(selection.match.normalizedRect, status);
            var selectionThickness = 3.5f * UiScale;
            DrawOutline(Expand(sourceRectScreen, selectionThickness + OutlineTextGap * UiScale), new Color(1f, 0.9f, 0.1f, 1f), selectionThickness);

            // The card (unlike the OCR outline, which must hug actual screen pixels) is
            // drawn in UiScale logical space so its text stays readable on high-DPI phones.
            var scale = UiScale;
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var logicalW = Screen.width / scale;
            var logicalH = Screen.height / scale;
            var sourceRect = new Rect(
                sourceRectScreen.x / scale,
                sourceRectScreen.y / scale,
                sourceRectScreen.width / scale,
                sourceRectScreen.height / scale);

            var cardRect = ResolveCardRect(sourceRect, logicalW, logicalH);
            DrawConnector(sourceRect, cardRect, selection.match.visibleAlpha);

            if (selection.hasItem)
            {
                var displayMatch = selection.match;
                displayMatch.isStable = true;
                DrawMatchCard(displayMatch, cardRect);

                if (selection.isLowConfidence)
                {
                    var pillRect = new Rect(cardRect.xMax - 146f, cardRect.y + 12f, 90f, 26f);
                    DrawFadedBox(pillRect, "BEST GUESS", 0.85f, new Color(0.7f, 0.4f, 0.05f, 0.95f), chipStyle);
                }

                DrawAddToCartButton(cardRect, selection.match.itemId, scale);
            }
            else
            {
                DrawNoInfoCard(cardRect, selection.match.sourceText);
            }

            var closeRect = new Rect(cardRect.xMax - 46f, cardRect.y + 6f, 40f, 40f);
            if (GUI.Button(closeRect, "×", iconButtonStyle) && tapController != null)
            {
                tapController.Clear();
            }

            RegisterBlockingRect(cardRect, scale);
            GUI.matrix = prevMatrix;
        }

        private void DrawAddToCartButton(Rect cardRect, string itemId, float scale)
        {
            if (cart == null || string.IsNullOrEmpty(itemId))
            {
                return;
            }

            var rect = new Rect(cardRect.x + 12f, cardRect.yMax - 48f, cardRect.width - 24f, 38f);
            var inCart = cart.Contains(itemId);
            var label = inCart ? "✓ In cart" : cart.IsFull ? "Cart full" : "Add to cart";

            var previousEnabled = GUI.enabled;
            GUI.enabled = !inCart && !cart.IsFull;
            if (GUI.Button(rect, label, panelButtonStyle))
            {
                cart.TryAdd(itemId);
            }

            GUI.enabled = previousEnabled;
            RegisterBlockingRect(rect, scale);
        }

        private void DrawNoInfoCard(Rect cardRect, string sourceText)
        {
            DrawFadedBox(cardRect, string.Empty, 1f, new Color(0.18f, 0.18f, 0.18f, 0.94f), badgeStyle);
            GUI.Label(new Rect(cardRect.x + 16f, cardRect.y + 12f, cardRect.width - 48f, 24f), Trim(sourceText, 48), panelTitleStyle);
            GUI.Label(new Rect(cardRect.x + 16f, cardRect.y + 44f, cardRect.width - 32f, 24f), "No catalog info for this item.", panelTextStyle);
        }

        private void DrawTapPrompt()
        {
            if (IsGuideVisible || currentSelection.HasValue || rawLines == null || rawLines.Count == 0)
            {
                return;
            }

            var scale = UiScale;
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var logicalW = Screen.width / scale;
            var logicalH = Screen.height / scale;
            var width = Mathf.Min(CardWidthLimit, logicalW - 24f);
            var rect = new Rect((logicalW - width) * 0.5f, logicalH - 64f - CartBarReservedHeight, width, 44f);
            DrawFadedBox(rect, "Tap a menu item to see calories and info.", 0.85f, new Color(0.08f, 0.08f, 0.08f, 0.85f), badgeStyle);
            GUI.matrix = prevMatrix;
        }

        // Operates in UiScale logical space: sourceRect and the returned rect are logical.
        private static Rect ResolveCardRect(Rect sourceRect, float logicalW, float logicalH)
        {
            var width = Mathf.Min(CardWidthLimit, logicalW - ScreenMargin * 2f);
            var x = Mathf.Clamp(sourceRect.center.x - width * 0.5f, ScreenMargin, logicalW - width - ScreenMargin);
            var y = sourceRect.yMax + CardAnchorGap;

            if (y + CardHeight > logicalH - ScreenMargin)
            {
                y = sourceRect.y - CardHeight - CardAnchorGap;
            }

            return new Rect(x, Mathf.Clamp(y, ScreenMargin, logicalH - CardHeight - ScreenMargin), width, CardHeight);
        }

        private void DrawConnector(Rect sourceRect, Rect cardRect, float visibleAlpha)
        {
            if (sourceRect.yMax > cardRect.y)
            {
                return;
            }

            var alpha = Mathf.Clamp01(visibleAlpha <= 0f ? 1f : visibleAlpha);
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
                // Bottom strip of the card is reserved for the Add-to-cart button.
                DrawAllergyChips(new Rect(cardRect.x + 12f, cardRect.y + 86f, cardRect.width - 24f, 24f), item.Allergens, alpha);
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
            lowConfidenceLineCache.Clear();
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
                fontSize = 15,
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
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                padding = new RectOffset(5, 5, 2, 2),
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

            cartChipButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };

            guideTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1f, 0.8f, 0.25f) }
            };

            guideBodyStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 16,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            guideButtonStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                fontStyle = FontStyle.Bold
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

        // Grows the rect so the outline band sits outside the text instead of covering it.
        private static Rect Expand(Rect rect, float amount)
        {
            return new Rect(rect.x - amount, rect.y - amount, rect.width + amount * 2f, rect.height + amount * 2f);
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
