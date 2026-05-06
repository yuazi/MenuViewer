using System;
using System.Collections.Generic;

namespace MenuViewer.Ocr
{
    public readonly struct OcrRecognitionResult
    {
        public OcrRecognitionResult(
            int frameId,
            double timestamp,
            IReadOnlyList<RecognizedTextLine> lines,
            int rotationDegrees,
            int attemptCount,
            string errorMessage = null,
            float qualityScore = 1f,
            string ocrEngine = null)
        {
            this.frameId = frameId;
            this.timestamp = timestamp;
            this.lines = lines ?? Array.Empty<RecognizedTextLine>();
            this.rotationDegrees = rotationDegrees;
            this.attemptCount = Math.Max(1, attemptCount);
            this.errorMessage = errorMessage ?? string.Empty;
            this.qualityScore = (float)Math.Max(0.0, Math.Min(1.0, qualityScore));
            this.ocrEngine = string.IsNullOrEmpty(ocrEngine) ? "mlkit" : ocrEngine;
        }

        public readonly int frameId;
        public readonly double timestamp;
        public readonly IReadOnlyList<RecognizedTextLine> lines;
        public readonly int rotationDegrees;
        public readonly int attemptCount;
        public readonly string errorMessage;

        /// <summary>Overall recognition quality in [0, 1]. Derived from per-line confidence and line density.</summary>
        public readonly float qualityScore;

        /// <summary>Which engine produced this result: "mlkit", "mlkit_preprocessed", or "vision".</summary>
        public readonly string ocrEngine;

        public int LineCount => lines?.Count ?? 0;
        public bool HasError => !string.IsNullOrWhiteSpace(errorMessage);
    }
}
