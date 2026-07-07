using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARSubsystems;

namespace MenuViewer.AR
{
    /// <summary>
    /// Drives the AR camera transform from ARKit's <see cref="HandheldARInputDevice"/> pose.
    /// Replaces <c>TrackedPoseDriver</c> to drive both position and rotation each frame and
    /// on <c>Application.onBeforeRender</c>.
    /// </summary>
    public sealed class ArCameraPoseDriver : MonoBehaviour
    {
        private bool loggedFirstPose;

        private void OnEnable()
        {
            Application.onBeforeRender += ApplyDevicePose;
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ApplyDevicePose;
        }

        private void Update()
        {
            ApplyDevicePose();
        }

        private void ApplyDevicePose()
        {
            var device = InputSystem.GetDevice<HandheldARInputDevice>();
            if (device == null)
            {
                return;
            }

            var rotation = device.deviceRotation.ReadValue();
            if (rotation.x == 0f && rotation.y == 0f && rotation.z == 0f && rotation.w == 0f)
            {
                return;
            }

            transform.localPosition = device.devicePosition.ReadValue();
            transform.localRotation = rotation * SensorToScreenRotation(Screen.orientation);

            if (!loggedFirstPose)
            {
                loggedFirstPose = true;
                Debug.Log($"[ArCameraPoseDriver] orientation={Screen.orientation}, raw rotation={rotation.eulerAngles}, final={transform.localRotation.eulerAngles}");
            }
        }

        /// <summary>
        /// ARKit delivers the <see cref="HandheldARInputDevice"/> pose in the landscape-right
        /// sensor frame, while AR Foundation's per-frame projection matrix is corrected for the
        /// interface orientation. Without compensation all 3D content is rolled about the view
        /// axis (≈90° in portrait — planes/reticle stand up instead of lying on the table) while
        /// the camera feed and OnGUI overlays stay upright and mask it. Post-multiplying this roll
        /// about the camera's forward (view) axis brings the 3D content back into the interface frame.
        /// </summary>
        public static Quaternion SensorToScreenRotation(ScreenOrientation orientation)
        {
            float roll = orientation switch
            {
                ScreenOrientation.Portrait => 90f,
                ScreenOrientation.PortraitUpsideDown => -90f,
                ScreenOrientation.LandscapeLeft => 180f,
                ScreenOrientation.LandscapeRight => 0f,
                _ => 90f
            };

            return Quaternion.AngleAxis(roll, Vector3.forward);
        }
    }
}
