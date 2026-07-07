using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace MenuViewer.Ocr
{
    [RequireComponent(typeof(ARCameraManager))]
    public sealed class ArCameraFrameOcrService : MonoBehaviour, IOcrService, IOcrDiagnosticsSource
    {
        [SerializeField] private float framesPerSecond = 2f;
        [SerializeField] private int maxImageDimension = 960;
        [SerializeField] private bool autoStart = true;
        [SerializeField] private float maxRecognitionSeconds = 3f;

        private readonly Queue<OcrRecognitionResult> pendingResults = new Queue<OcrRecognitionResult>();
        private readonly object resultLock = new object();

        private ARCameraManager cameraManager;
        private bool running;
        private bool recognitionInFlight;
        private double recognitionStartedAt;
        private int recognitionFrameId;
        private float nextFrameTime;
        private int frameId;

        public event Action<IReadOnlyList<RecognizedTextLine>> OnLinesRecognized;
        public event Action<OcrRecognitionResult> OnRecognitionResult;

        public OcrRecognitionResult LastResult { get; private set; }
        public bool IsRunning => running;
        public bool IsAvailable => NativeOcrBridge.IsAvailable;

        public void Start()
        {
            running = true;
        }

        public void Stop()
        {
            running = false;
            recognitionInFlight = false;
        }

        private void Awake()
        {
            cameraManager = GetComponent<ARCameraManager>();
        }

        private void OnEnable()
        {
            cameraManager = cameraManager == null ? GetComponent<ARCameraManager>() : cameraManager;
            cameraManager.frameReceived += HandleFrameReceived;
            NativeOcrBridge.RecognitionResultCompleted += HandleNativeRecognitionCompleted;

            if (autoStart)
            {
                Start();
            }
        }

        private void OnDisable()
        {
            Stop();

            if (cameraManager != null)
            {
                cameraManager.frameReceived -= HandleFrameReceived;
            }

            NativeOcrBridge.RecognitionResultCompleted -= HandleNativeRecognitionCompleted;
        }

        private void Update()
        {
            while (true)
            {
                OcrRecognitionResult result;
                lock (resultLock)
                {
                    if (!running)
                    {
                        pendingResults.Clear();
                        return;
                    }

                    if (pendingResults.Count == 0)
                    {
                        return;
                    }

                    result = pendingResults.Dequeue();
                }

                LastResult = result;
                if (result.frameId == recognitionFrameId || result.frameId == 0)
                {
                    recognitionInFlight = false;
                }

                OnRecognitionResult?.Invoke(result);
                OnLinesRecognized?.Invoke(result.lines);
            }
        }

        private void HandleFrameReceived(ARCameraFrameEventArgs args)
        {
            if (!running || !NativeOcrBridge.IsAvailable)
            {
                return;
            }

            var now = Time.realtimeSinceStartup;
            if (recognitionInFlight)
            {
                if (now - recognitionStartedAt < maxRecognitionSeconds)
                {
                    return;
                }

                recognitionInFlight = false;
            }

            var interval = framesPerSecond <= 0f ? 0.5f : 1f / framesPerSecond;
            if (now < nextFrameTime)
            {
                return;
            }

            nextFrameTime = now + interval;

            if (!cameraManager.TryAcquireLatestCpuImage(out var image))
            {
                return;
            }

            try
            {
                SubmitImage(image);
            }
            finally
            {
                image.Dispose();
            }
        }

        private void SubmitImage(XRCpuImage image)
        {
            var scale = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(image.width, image.height) / (float)Mathf.Max(1, maxImageDimension)));
            var outputDimensions = new Vector2Int(Mathf.Max(1, image.width / scale), Mathf.Max(1, image.height / scale));
            var conversionParams = new XRCpuImage.ConversionParams
            {
                inputRect = new RectInt(0, 0, image.width, image.height),
                outputDimensions = outputDimensions,
                outputFormat = TextureFormat.RGBA32,
                // No transformation: the iOS bridge applies UIImageOrientation for rotation.
                // A MirrorY flip here can't be undone by rotation, leaving OCR to read mirrored text.
                transformation = XRCpuImage.Transformation.None
            };

            var dataSize = image.GetConvertedDataSize(conversionParams);
            using (var buffer = new NativeArray<byte>(dataSize, Allocator.Temp))
            {
                image.Convert(conversionParams, buffer);
                var rgba = buffer.ToArray();
                var submittedFrameId = ++frameId;
                recognitionInFlight = true;
                recognitionStartedAt = Time.realtimeSinceStartupAsDouble;
                recognitionFrameId = submittedFrameId;

                if (!NativeOcrBridge.RecognizeRgba(
                    rgba,
                    outputDimensions.x,
                    outputDimensions.y,
                    GetScreenRotationDegrees(),
                    submittedFrameId,
                    recognitionStartedAt))
                {
                    recognitionInFlight = false;
                }
            }
        }

        private void HandleNativeRecognitionCompleted(OcrRecognitionResult result)
        {
            lock (resultLock)
            {
                pendingResults.Enqueue(result);
            }
        }

        private static int GetScreenRotationDegrees()
        {
            switch (Screen.orientation)
            {
                case ScreenOrientation.LandscapeLeft:
                    return 90;
                case ScreenOrientation.LandscapeRight:
                    return 270;
                case ScreenOrientation.PortraitUpsideDown:
                    return 180;
                default:
                    return 0;
            }
        }
    }
}
