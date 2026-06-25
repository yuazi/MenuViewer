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
            transform.localRotation = rotation;

            if (!loggedFirstPose)
            {
                loggedFirstPose = true;
                Debug.Log($"[ArCameraPoseDriver] orientation={Screen.orientation}, raw rotation={rotation.eulerAngles}, final={transform.localRotation.eulerAngles}");
            }
        }

    }
}
