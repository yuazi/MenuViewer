using UnityEngine;

namespace MenuViewer.Overlay
{
    public enum FirstUseGuideStep
    {
        ScanMenu,
        TapMenuItem,
        AddToCart,
        ChooseCartItem,
        PlaceOnTable,
        Success
    }

    public sealed class FirstUseGuide
    {
        public const string CompletionKey = "MenuViewer.FirstUseGuideDone.v1";

        public FirstUseGuide()
        {
            var completed = PlayerPrefs.GetInt(CompletionKey, 0) == 1;
            CurrentStep = completed ? FirstUseGuideStep.Success : FirstUseGuideStep.ScanMenu;
            IsVisible = !completed;
        }

        public FirstUseGuideStep CurrentStep { get; private set; }
        public bool IsVisible { get; private set; }

        public void Observe(
            bool hasTappableMenuItem,
            bool hasSelectedItem,
            bool hasCartItem,
            bool hasPendingPlacement,
            bool hasPlacement)
        {
            if (!IsVisible)
            {
                return;
            }

            var observedStep = FirstUseGuideStep.ScanMenu;
            if (hasTappableMenuItem)
            {
                observedStep = FirstUseGuideStep.TapMenuItem;
            }

            if (hasSelectedItem)
            {
                observedStep = FirstUseGuideStep.AddToCart;
            }

            if (hasCartItem)
            {
                observedStep = FirstUseGuideStep.ChooseCartItem;
            }

            if (hasPendingPlacement)
            {
                observedStep = FirstUseGuideStep.PlaceOnTable;
            }

            if (hasPlacement)
            {
                observedStep = FirstUseGuideStep.Success;
            }

            if ((int)observedStep > (int)CurrentStep)
            {
                CurrentStep = observedStep;
            }
        }

        public void Dismiss()
        {
            PlayerPrefs.SetInt(CompletionKey, 1);
            PlayerPrefs.Save();
            IsVisible = false;
        }

        public void Replay()
        {
            CurrentStep = FirstUseGuideStep.ScanMenu;
            IsVisible = true;
        }

        public void Reset()
        {
            PlayerPrefs.DeleteKey(CompletionKey);
            PlayerPrefs.Save();
            CurrentStep = FirstUseGuideStep.ScanMenu;
            IsVisible = true;
        }
    }
}
