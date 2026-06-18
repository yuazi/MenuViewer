using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARSubsystems;

namespace MenuViewer.AR
{
    /// <summary>
    /// Drives the AR camera transform from ARKit's <see cref="HandheldARInputDevice"/> pose.
    /// Replaces <c>TrackedPoseDriver</c> because the pose ARKit delivers through the input
    /// device is in the camera sensor's landscape-right frame (x axis along the long side of
    /// the device, toward the home-button end), while the projection matrix AR Foundation
    /// applies per frame is corrected for the interface orientation. Applying the raw pose
    /// therefore rolls every 3D object ~90° about the view axis in portrait — the camera feed
    /// and OnGUI overlays stay upright, which masks the bug. This driver applies the missing
    /// sensor-to-screen rotation itself.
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
                Debug.Log($"ArCameraPoseDriver: driving camera from HandheldARInputDevice, orientation={Screen.orientation}.");
            }
        }

        /// <summary>
        /// Rotation from ARKit's landscape-right sensor frame into the current screen
        /// orientation, applied about the camera's forward (view) axis.
        /// </summary>
        public static Quaternion SensorToScreenRotation(ScreenOrientation orientation)
        {
            switch (orientation)
            {
                case ScreenOrientation.Portrait:
                    return Quaternion.Euler(0f, 0f, 90f);
                case ScreenOrientation.PortraitUpsideDown:
                    return Quaternion.Euler(0f, 0f, -90f);
                case ScreenOrientation.LandscapeLeft:
                    return Quaternion.Euler(0f, 0f, 180f);
                case ScreenOrientation.LandscapeRight:
                    // LandscapeRight is the sensor's native frame.
                    return Quaternion.identity;
                default:
                    // Unknown / AutoRotation: iOS reports these transiently before the
                    // window settles at launch. The app is locked to Portrait, so fall
                    // back to the Portrait roll instead of identity — leaving identity
                    // here renders all 3D content rolled 90° on devices that lose the
                    // launch-time orientation-settle race (e.g. faster phones / newer iOS).
                    return Quaternion.Euler(0f, 0f, 90f);
            }
        }
    }
}
