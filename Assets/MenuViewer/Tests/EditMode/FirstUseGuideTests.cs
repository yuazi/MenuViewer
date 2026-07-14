using MenuViewer.Overlay;
using NUnit.Framework;
using UnityEngine;

namespace MenuViewer.Tests.EditMode
{
    public sealed class FirstUseGuideTests
    {
        private bool hadCompletion;
        private int savedCompletion;

        [SetUp]
        public void SetUp()
        {
            hadCompletion = PlayerPrefs.HasKey(FirstUseGuide.CompletionKey);
            savedCompletion = PlayerPrefs.GetInt(FirstUseGuide.CompletionKey, 0);
            PlayerPrefs.DeleteKey(FirstUseGuide.CompletionKey);
        }

        [TearDown]
        public void TearDown()
        {
            if (hadCompletion)
            {
                PlayerPrefs.SetInt(FirstUseGuide.CompletionKey, savedCompletion);
            }
            else
            {
                PlayerPrefs.DeleteKey(FirstUseGuide.CompletionKey);
            }

            PlayerPrefs.Save();
        }

        [Test]
        public void Observe_UserMilestones_AdvancesThroughFullGuide()
        {
            var guide = new FirstUseGuide();

            Assert.IsTrue(guide.IsVisible);
            Assert.AreEqual(FirstUseGuideStep.ScanMenu, guide.CurrentStep);

            guide.Observe(true, false, false, false, false);
            Assert.AreEqual(FirstUseGuideStep.TapMenuItem, guide.CurrentStep);

            guide.Observe(true, true, false, false, false);
            Assert.AreEqual(FirstUseGuideStep.AddToCart, guide.CurrentStep);

            guide.Observe(true, true, true, false, false);
            Assert.AreEqual(FirstUseGuideStep.ChooseCartItem, guide.CurrentStep);

            guide.Observe(true, true, true, true, false);
            Assert.AreEqual(FirstUseGuideStep.PlaceOnTable, guide.CurrentStep);

            guide.Observe(false, false, false, false, true);
            Assert.AreEqual(FirstUseGuideStep.Success, guide.CurrentStep);
        }

        [Test]
        public void Observe_EarlierStateAfterProgress_DoesNotMoveBackward()
        {
            var guide = new FirstUseGuide();
            guide.Observe(true, true, true, false, false);

            guide.Observe(false, false, false, false, false);

            Assert.AreEqual(FirstUseGuideStep.ChooseCartItem, guide.CurrentStep);
        }

        [Test]
        public void Dismiss_PersistsCompletionForNextLaunch()
        {
            var guide = new FirstUseGuide();

            guide.Dismiss();
            var nextLaunch = new FirstUseGuide();

            Assert.IsFalse(nextLaunch.IsVisible);
            Assert.AreEqual(FirstUseGuideStep.Success, nextLaunch.CurrentStep);
        }

        [Test]
        public void Replay_CompletedGuide_StartsAgainAtScanStep()
        {
            var guide = new FirstUseGuide();
            guide.Dismiss();

            guide.Replay();

            Assert.IsTrue(guide.IsVisible);
            Assert.AreEqual(FirstUseGuideStep.ScanMenu, guide.CurrentStep);
        }

        [Test]
        public void Reset_ClearsPersistedCompletionAndShowsFirstStep()
        {
            var guide = new FirstUseGuide();
            guide.Dismiss();

            guide.Reset();
            var nextLaunch = new FirstUseGuide();

            Assert.IsTrue(guide.IsVisible);
            Assert.AreEqual(FirstUseGuideStep.ScanMenu, guide.CurrentStep);
            Assert.IsTrue(nextLaunch.IsVisible);
        }
    }
}
