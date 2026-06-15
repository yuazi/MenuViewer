using UnityEngine;
using UnityEngine.XR.ARFoundation;
#if UNITY_IOS && !UNITY_EDITOR
using UnityEngine.XR.ARKit;
#endif

namespace MenuViewer.AR
{
    /// <summary>
    /// Enables ARKit's native coaching overlay (the "move your iPhone" animation) with a
    /// horizontal-plane goal. ARKit dismisses it automatically once a plane is found and
    /// re-shows it if tracking degrades. No-op outside iOS device builds.
    /// </summary>
    public sealed class ArCoachingOverlayConfigurator : MonoBehaviour
    {
        [SerializeField] private ARSession session;

        public void Configure(ARSession arSession)
        {
            session = arSession;
            enabled = true;
        }

        private void Update()
        {
#if UNITY_IOS && !UNITY_EDITOR
            // The session subsystem only exists once the ARSession has initialized, so poll
            // until it is available, configure once, then stop ticking.
            if (session == null || session.subsystem is not ARKitSessionSubsystem arKitSession)
            {
                return;
            }

            arKitSession.requestedCoachingGoal = ARCoachingGoal.HorizontalPlane;
            arKitSession.coachingActivatesAutomatically = true;
            enabled = false;
#else
            enabled = false;
#endif
        }
    }
}
