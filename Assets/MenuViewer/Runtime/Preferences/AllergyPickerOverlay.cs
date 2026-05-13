using System.Collections.Generic;
using MenuViewer.Food;
using MenuViewer.Ocr;
using MenuViewer.Overlay;
using UnityEngine;

namespace MenuViewer.Preferences
{
    public sealed class AllergyPickerOverlay : MonoBehaviour
    {
        private static readonly AllergyTag[] PickableTags =
        {
            AllergyTag.Nuts,
            AllergyTag.Peanuts,
            AllergyTag.Gluten,
            AllergyTag.Dairy,
            AllergyTag.Egg,
            AllergyTag.Soy,
            AllergyTag.Fish,
            AllergyTag.Shellfish
        };

        private const float PanelWidth = 460f;
        private const float PanelHeight = 660f;

        [SerializeField] private AllergyPreferenceService preferences;

        private IOcrService ocrService;
        private MenuTapSelectionController tapController;
        private readonly HashSet<AllergyTag> draft = new HashSet<AllergyTag>();
        private bool visible;
        private bool ocrPausedByMe;

        private GUIStyle panelStyle;
        private GUIStyle titleStyle;
        private GUIStyle bodyStyle;
        private GUIStyle rowButtonStyle;
        private GUIStyle primaryButtonStyle;
        private GUIStyle secondaryButtonStyle;
        private Texture2D backdropTexture;

        public bool IsVisible => visible;

        public void Configure(AllergyPreferenceService prefs, IOcrService ocr, MenuTapSelectionController tap)
        {
            preferences = prefs;
            ocrService = ocr;
            tapController = tap;
        }

        public void SetVisible(bool show)
        {
            if (show == visible)
            {
                return;
            }

            visible = show;
            if (visible)
            {
                draft.Clear();
                if (preferences != null)
                {
                    foreach (var tag in preferences.Allergens)
                    {
                        draft.Add(tag);
                    }
                }

                if (tapController != null)
                {
                    tapController.Clear();
                    tapController.enabled = false;
                }

                if (preferences != null && !preferences.HasCompletedFirstLaunch && ocrService != null)
                {
                    ocrService.Stop();
                    ocrPausedByMe = true;
                }
            }
            else
            {
                if (tapController != null)
                {
                    tapController.enabled = true;
                }

                if (ocrPausedByMe && ocrService != null)
                {
                    ocrService.Start();
                }

                ocrPausedByMe = false;
            }
        }

        private void OnGUI()
        {
            if (!visible)
            {
                return;
            }

            EnsureStyles();

            var previousDepth = GUI.depth;
            GUI.depth = -100;

            var fullScreen = new Rect(0f, 0f, Screen.width, Screen.height);
            var previousColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(fullScreen, backdropTexture);
            GUI.color = previousColor;

            var panelRect = new Rect(
                (Screen.width - PanelWidth) * 0.5f,
                (Screen.height - PanelHeight) * 0.5f,
                PanelWidth,
                PanelHeight);

            GUILayout.BeginArea(panelRect, panelStyle);
            GUILayout.Label("What are you allergic to?", titleStyle);
            GUILayout.Label("We'll highlight menu items in red if they contain any of these. You can change this any time.", bodyStyle);
            GUILayout.Space(12f);

            foreach (var tag in PickableTags)
            {
                var was = draft.Contains(tag);
                var label = (was ? "  [X]   " : "  [  ]   ") + LabelFor(tag);
                if (GUILayout.Button(label, rowButtonStyle, GUILayout.Height(48f)))
                {
                    if (was)
                    {
                        draft.Remove(tag);
                    }
                    else
                    {
                        draft.Add(tag);
                    }
                }
                GUILayout.Space(4f);
            }

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            var canCancel = preferences != null && preferences.HasCompletedFirstLaunch;
            if (canCancel)
            {
                if (GUILayout.Button("Cancel", secondaryButtonStyle, GUILayout.Height(52f)))
                {
                    SetVisible(false);
                }
                GUILayout.Space(8f);
            }

            if (GUILayout.Button("Save", primaryButtonStyle, GUILayout.Height(52f)))
            {
                if (preferences != null)
                {
                    preferences.SetAllergens(draft);
                    preferences.CompleteFirstLaunch();
                }

                SetVisible(false);
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            if ((Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp)
                && !panelRect.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
            }

            GUI.depth = previousDepth;
        }

        private static string LabelFor(AllergyTag tag)
        {
            switch (tag)
            {
                case AllergyTag.Nuts:
                    return "Tree nuts";
                case AllergyTag.Peanuts:
                    return "Peanuts";
                case AllergyTag.Gluten:
                    return "Gluten";
                case AllergyTag.Dairy:
                    return "Dairy";
                case AllergyTag.Egg:
                    return "Egg";
                case AllergyTag.Soy:
                    return "Soy";
                case AllergyTag.Fish:
                    return "Fish";
                case AllergyTag.Shellfish:
                    return "Shellfish";
                default:
                    return tag.ToString();
            }
        }

        private void EnsureStyles()
        {
            if (panelStyle != null)
            {
                return;
            }

            backdropTexture = new Texture2D(1, 1);
            backdropTexture.SetPixel(0, 0, Color.white);
            backdropTexture.Apply();

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(22, 22, 20, 20),
                alignment = TextAnchor.UpperLeft
            };

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 24,
                fontStyle = FontStyle.Bold,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                wordWrap = true,
                normal = { textColor = new Color(0.85f, 0.85f, 0.85f) }
            };

            rowButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 18,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 4, 4)
            };

            primaryButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold
            };

            secondaryButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 18
            };
        }

        private void OnDestroy()
        {
            if (backdropTexture != null)
            {
                Destroy(backdropTexture);
            }
        }
    }
}
