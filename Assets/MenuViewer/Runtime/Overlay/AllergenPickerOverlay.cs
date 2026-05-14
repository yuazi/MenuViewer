using System.Collections.Generic;
using MenuViewer.Food;
using UnityEngine;

namespace MenuViewer.Overlay
{
    public sealed class AllergenPickerOverlay : MonoBehaviour
    {
        private static readonly AllergyTag[] AllTags =
        {
            AllergyTag.Gluten, AllergyTag.Dairy, AllergyTag.Egg,
            AllergyTag.Nuts, AllergyTag.Peanuts, AllergyTag.Soy,
            AllergyTag.Fish, AllergyTag.Shellfish
        };

        private UserAllergenProfile profile;
        private readonly HashSet<AllergyTag> draft = new HashSet<AllergyTag>();
        private bool visible;
        private bool isFirstLaunch;

        private GUIStyle backdropStyle;
        private GUIStyle modalStyle;
        private GUIStyle titleStyle;
        private GUIStyle bodyStyle;
        private GUIStyle toggleStyle;
        private GUIStyle primaryButtonStyle;
        private GUIStyle secondaryButtonStyle;
        private Texture2D backdropTexture;
        private Texture2D modalTexture;

        public bool IsVisible => visible;

        public void Configure(UserAllergenProfile userAllergenProfile)
        {
            profile = userAllergenProfile;
        }

        public void ShowFirstLaunch()
        {
            if (profile == null) return;
            profile.Load();
            isFirstLaunch = true;
            CopyProfileToDraft();
            visible = true;
        }

        public void Show()
        {
            if (profile == null) return;
            isFirstLaunch = false;
            CopyProfileToDraft();
            visible = true;
        }

        public void Hide()
        {
            visible = false;
        }

        private void CopyProfileToDraft()
        {
            draft.Clear();
            foreach (var tag in AllTags)
                if (profile.Contains(tag)) draft.Add(tag);
        }

        private void OnGUI()
        {
            if (!visible) return;
            EnsureStyles();

            var scale = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 700f, 1f, 2.2f);
            var prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            var logicalW = Screen.width / scale;
            var logicalH = Screen.height / scale;

            var prevColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0f, 0f, logicalW, logicalH), backdropTexture);
            GUI.color = prevColor;

            var modalWidth = Mathf.Min(420f, logicalW - 32f);
            var modalHeight = Mathf.Min(540f, logicalH - 64f);
            var modalRect = new Rect(
                (logicalW - modalWidth) * 0.5f,
                (logicalH - modalHeight) * 0.5f,
                modalWidth,
                modalHeight);

            GUI.DrawTexture(modalRect, modalTexture);

            const float padding = 20f;
            var contentX = modalRect.x + padding;
            var contentW = modalRect.width - padding * 2f;
            var y = modalRect.y + 16f;

            GUI.Label(new Rect(contentX, y, contentW, 30f), isFirstLaunch ? "Any allergies?" : "Edit allergens", titleStyle);
            y += 36f;
            GUI.Label(new Rect(contentX, y, contentW, 36f), "Tap any allergens you want flagged on the menu. You can change this later.", bodyStyle);
            y += 42f;

            const float rowHeight = 32f;
            foreach (var tag in AllTags)
            {
                var current = draft.Contains(tag);
                var next = GUI.Toggle(new Rect(contentX, y, contentW, rowHeight), current, "  " + tag, toggleStyle);
                if (next != current)
                {
                    if (next) draft.Add(tag);
                    else draft.Remove(tag);
                }
                y += rowHeight;
            }

            const float buttonHeight = 44f;
            var buttonY = modalRect.yMax - buttonHeight - padding;
            const float buttonGap = 10f;
            var buttonWidth = (contentW - buttonGap) * 0.5f;

            if (GUI.Button(new Rect(contentX, buttonY, buttonWidth, buttonHeight), isFirstLaunch ? "Skip" : "Cancel", secondaryButtonStyle))
            {
                if (isFirstLaunch)
                {
                    foreach (var tag in AllTags) profile.Set(tag, false);
                    profile.CompleteFirstLaunch();
                }
                Hide();
                GUI.matrix = prevMatrix;
                return;
            }

            if (GUI.Button(new Rect(contentX + buttonWidth + buttonGap, buttonY, buttonWidth, buttonHeight), "Save", primaryButtonStyle))
            {
                foreach (var tag in AllTags) profile.Set(tag, draft.Contains(tag));
                if (isFirstLaunch) profile.CompleteFirstLaunch();
                Hide();
                GUI.matrix = prevMatrix;
                return;
            }

            GUI.matrix = prevMatrix;

            var evt = Event.current.type;
            if (evt != EventType.Layout && evt != EventType.Repaint && evt != EventType.Used)
            {
                Event.current.Use();
            }
        }

        private void EnsureStyles()
        {
            if (backdropTexture == null)
            {
                backdropTexture = new Texture2D(1, 1);
                backdropTexture.SetPixel(0, 0, Color.white);
                backdropTexture.Apply();
            }

            if (modalTexture == null)
            {
                modalTexture = new Texture2D(1, 1);
                modalTexture.SetPixel(0, 0, new Color(0.12f, 0.12f, 0.14f, 0.98f));
                modalTexture.Apply();
            }

            if (titleStyle != null) return;

            backdropStyle = new GUIStyle(GUI.skin.box);
            modalStyle = new GUIStyle(GUI.skin.box);

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = true,
                normal = { textColor = new Color(0.85f, 0.85f, 0.85f) }
            };

            toggleStyle = new GUIStyle(GUI.skin.toggle)
            {
                fontSize = 16,
                normal = { textColor = Color.white },
                onNormal = { textColor = Color.white },
                hover = { textColor = Color.white },
                onHover = { textColor = Color.white },
                active = { textColor = Color.white },
                onActive = { textColor = Color.white },
                focused = { textColor = Color.white },
                onFocused = { textColor = Color.white }
            };

            primaryButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };

            secondaryButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 16
            };
        }

        private void OnDestroy()
        {
            if (backdropTexture != null) Destroy(backdropTexture);
            if (modalTexture != null) Destroy(modalTexture);
        }
    }
}
