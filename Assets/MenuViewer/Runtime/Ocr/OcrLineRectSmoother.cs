using System;
using System.Collections.Generic;
using UnityEngine;

namespace MenuViewer.Ocr
{
    /// <summary>
    /// Damps per-line rect jitter between OCR frames. ML Kit re-detects each line from
    /// scratch every frame, so the same physical text line comes back with a slightly
    /// different bounding box each time and the drawn outlines shimmer. This blends each
    /// line's rect toward the previous frame's rect for the same text, and snaps when the
    /// line genuinely moved (camera pan) so the boxes never lag far behind reality.
    /// </summary>
    public sealed class OcrLineRectSmoother
    {
        /// <summary>Weight of the newly detected rect per update (lower = steadier).</summary>
        public const float DefaultBlendFactor = 0.45f;

        /// <summary>Normalized center jump beyond which smoothing is bypassed.</summary>
        public const float DefaultSnapDistance = 0.08f;

        private readonly float blendFactor;
        private readonly float snapDistance;
        private readonly List<RecognizedTextLine> previous = new List<RecognizedTextLine>();
        private readonly List<bool> previousConsumed = new List<bool>();

        public OcrLineRectSmoother(float blendFactor = DefaultBlendFactor, float snapDistance = DefaultSnapDistance)
        {
            this.blendFactor = Mathf.Clamp01(blendFactor);
            this.snapDistance = Mathf.Max(0f, snapDistance);
        }

        public void Reset()
        {
            previous.Clear();
            previousConsumed.Clear();
        }

        public IReadOnlyList<RecognizedTextLine> Smooth(IReadOnlyList<RecognizedTextLine> lines)
        {
            if (lines == null || lines.Count == 0)
            {
                Reset();
                return Array.Empty<RecognizedTextLine>();
            }

            previousConsumed.Clear();
            for (var i = 0; i < previous.Count; i++)
            {
                previousConsumed.Add(false);
            }

            var smoothed = new List<RecognizedTextLine>(lines.Count);
            foreach (var line in lines)
            {
                var result = line;
                if (TryClaimPrevious(line, out var previousRect))
                {
                    result.normalizedRect = BlendRect(previousRect, line.normalizedRect);
                }

                smoothed.Add(result);
            }

            previous.Clear();
            previous.AddRange(smoothed);
            return smoothed;
        }

        private bool TryClaimPrevious(RecognizedTextLine line, out Rect previousRect)
        {
            var bestIndex = -1;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < previous.Count; i++)
            {
                if (previousConsumed[i] || !string.Equals(previous[i].text, line.text, StringComparison.Ordinal))
                {
                    continue;
                }

                var distance = Vector2.Distance(previous[i].normalizedRect.center, line.normalizedRect.center);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0 || bestDistance > snapDistance)
            {
                previousRect = default;
                return false;
            }

            previousConsumed[bestIndex] = true;
            previousRect = previous[bestIndex].normalizedRect;
            return true;
        }

        private Rect BlendRect(Rect from, Rect to)
        {
            return new Rect(
                Mathf.Lerp(from.x, to.x, blendFactor),
                Mathf.Lerp(from.y, to.y, blendFactor),
                Mathf.Lerp(from.width, to.width, blendFactor),
                Mathf.Lerp(from.height, to.height, blendFactor));
        }
    }
}
