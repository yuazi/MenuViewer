using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

#if UNITY_IOS && !UNITY_EDITOR
using AOT;
#endif

namespace MenuViewer.Ocr
{
    public static class NativeOcrBridge
    {
        public static event Action<IReadOnlyList<RecognizedTextLine>> RecognitionCompleted;
        public static event Action<OcrRecognitionResult> RecognitionResultCompleted;

#if UNITY_IOS && !UNITY_EDITOR
        private delegate void NativeOcrCallback(IntPtr json);

        private static readonly NativeOcrCallback Callback = HandleNativeResult;
        private static bool initialized;

        [DllImport("__Internal")]
        private static extern void _MenuViewer_SetOcrCallback(NativeOcrCallback callback);

        [DllImport("__Internal")]
        private static extern void _MenuViewer_RecognizeTextRgba(
            IntPtr rgba,
            int width,
            int height,
            int rotationDegrees,
            int frameId,
            double timestamp);
#endif

        public static bool IsAvailable
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public static bool RecognizeRgba(byte[] rgba, int width, int height, int rotationDegrees, int frameId, double timestamp)
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (rgba == null || rgba.Length == 0 || width <= 0 || height <= 0)
            {
                return false;
            }

            EnsureInitialized();

            var handle = GCHandle.Alloc(rgba, GCHandleType.Pinned);
            try
            {
                _MenuViewer_RecognizeTextRgba(handle.AddrOfPinnedObject(), width, height, rotationDegrees, frameId, timestamp);
            }
            finally
            {
                handle.Free();
            }

            return true;
#else
            return false;
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        private static void EnsureInitialized()
        {
            if (initialized)
            {
                return;
            }

            _MenuViewer_SetOcrCallback(Callback);
            initialized = true;
        }

        [MonoPInvokeCallback(typeof(NativeOcrCallback))]
        private static void HandleNativeResult(IntPtr jsonPointer)
        {
            var json = Marshal.PtrToStringAnsi(jsonPointer);
            DispatchJson(json);
        }
#else
        private static void HandleNativeResult(IntPtr jsonPointer)
        {
            var json = Marshal.PtrToStringAnsi(jsonPointer);
            DispatchJson(json);
        }
#endif

        private static void DispatchJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                DispatchResult(new OcrRecognitionResult(0, 0, Array.Empty<RecognizedTextLine>(), 0, 1, "Native OCR returned an empty result.", 0f));
                return;
            }

            try
            {
                var result = JsonUtility.FromJson<NativeTextResultDto>(json);
                if (result == null || result.lines == null)
                {
                    DispatchResult(new OcrRecognitionResult(0, 0, Array.Empty<RecognizedTextLine>(), 0, 1, "Native OCR returned malformed JSON.", 0f));
                    return;
                }

                var lines = new RecognizedTextLine[result.lines.Length];
                for (var index = 0; index < result.lines.Length; index++)
                {
                    var line = result.lines[index];
                    lines[index] = new RecognizedTextLine(
                        line.text,
                        line.confidence,
                        new Rect(line.x, line.y, line.width, line.height),
                        result.timestamp,
                        result.frameId);
                }

                DispatchResult(new OcrRecognitionResult(
                    result.frameId,
                    result.timestamp,
                    lines,
                    result.rotationDegrees,
                    result.attemptCount,
                    result.errorMessage,
                    result.qualityScore,
                    result.ocrEngine));
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[NativeOcrBridge] Failed to parse native OCR result: {exception.Message}");
                DispatchResult(new OcrRecognitionResult(0, 0, Array.Empty<RecognizedTextLine>(), 0, 1, exception.Message, 0f));
            }
        }

        private static void DispatchResult(OcrRecognitionResult result)
        {
            RecognitionResultCompleted?.Invoke(result);
            RecognitionCompleted?.Invoke(result.lines);
        }

#pragma warning disable 0649
        [Serializable]
        private sealed class NativeTextResultDto
        {
            public int frameId;
            public double timestamp;
            public int rotationDegrees;
            public int attemptCount;
            public string errorMessage;
            public float qualityScore;
            public string ocrEngine;
            public NativeTextLineDto[] lines;
        }

        [Serializable]
        private sealed class NativeTextLineDto
        {
            public string text;
            public float confidence;
            public float x;
            public float y;
            public float width;
            public float height;
        }
#pragma warning restore 0649
    }
}
