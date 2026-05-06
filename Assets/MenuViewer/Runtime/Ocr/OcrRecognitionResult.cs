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
            string errorMessage = null)
        {
            this.frameId = frameId;
            this.timestamp = timestamp;
            this.lines = lines ?? Array.Empty<RecognizedTextLine>();
            this.rotationDegrees = rotationDegrees;
            this.attemptCount = Math.Max(1, attemptCount);
            this.errorMessage = errorMessage ?? string.Empty;
        }

        public readonly int frameId;
        public readonly double timestamp;
        public readonly IReadOnlyList<RecognizedTextLine> lines;
        public readonly int rotationDegrees;
        public readonly int attemptCount;
        public readonly string errorMessage;

        public int LineCount => lines?.Count ?? 0;
        public bool HasError => !string.IsNullOrWhiteSpace(errorMessage);
    }
}
