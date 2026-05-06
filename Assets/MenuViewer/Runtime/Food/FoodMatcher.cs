using System;
using System.Collections.Generic;
using MenuViewer.Ocr;
using UnityEngine;

namespace MenuViewer.Food
{
    public sealed class FoodMatcher
    {
        public const float DefaultMatchThreshold = 0.82f;

        private readonly float matchThreshold;

        public FoodMatcher(float matchThreshold = DefaultMatchThreshold)
        {
            this.matchThreshold = Mathf.Clamp01(matchThreshold);
        }

        public IReadOnlyList<FoodMatch> Match(IReadOnlyList<RecognizedTextLine> lines, FoodCatalog catalog)
        {
            var matchesByItem = new Dictionary<string, FoodMatch>(StringComparer.OrdinalIgnoreCase);

            if (lines == null || catalog == null)
            {
                return Array.Empty<FoodMatch>();
            }

            foreach (var line in lines)
            {
                var normalizedLine = FoodTextNormalizer.Normalize(line.text);
                if (normalizedLine.Length == 0)
                {
                    continue;
                }

                // confidence=1 → multiplier=1 (existing behaviour preserved).
                // confidence=0 → multiplier=0.7 (low-confidence lines are discounted, not dropped).
                var confidenceMultiplier = 0.7f + 0.3f * Mathf.Clamp01(line.confidence);

                foreach (var item in catalog.Items)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    var score = ScoreItem(normalizedLine, item) * confidenceMultiplier;
                    if (score < matchThreshold)
                    {
                        continue;
                    }

                    var candidate = new FoodMatch(
                        item.Id,
                        item.DisplayName,
                        line.text,
                        score,
                        line.normalizedRect,
                        line.timestamp,
                        line.frameId);

                    if (!matchesByItem.TryGetValue(item.Id, out var current) || candidate.score > current.score)
                    {
                        matchesByItem[item.Id] = candidate;
                    }
                }
            }

            var matches = new List<FoodMatch>(matchesByItem.Values);
            matches.Sort((left, right) => right.score.CompareTo(left.score));
            return matches;
        }

        private static float ScoreItem(string normalizedLine, FoodItemDefinition item)
        {
            // Generate a confusion-corrected alternative once per line, outside the alias loop.
            var correctedLine = FoodTextNormalizer.ApplyOcrConfusions(normalizedLine);
            var hasCorrected = !string.Equals(correctedLine, normalizedLine, StringComparison.Ordinal);

            var best = 0f;

            foreach (var alias in item.Aliases)
            {
                var normalizedAlias = FoodTextNormalizer.Normalize(alias);
                if (normalizedAlias.Length == 0)
                {
                    continue;
                }

                // Exact / whole-phrase match on original or corrected form → perfect score.
                if (normalizedLine == normalizedAlias || ContainsWholePhrase(normalizedLine, normalizedAlias))
                {
                    return 1f;
                }

                if (hasCorrected && (correctedLine == normalizedAlias || ContainsWholePhrase(correctedLine, normalizedAlias)))
                {
                    return 1f;
                }

                var scoreOriginal = ScoreAlias(normalizedLine, normalizedAlias);
                var scoreCorrected = hasCorrected ? ScoreAlias(correctedLine, normalizedAlias) : scoreOriginal;
                best = Mathf.Max(best, Mathf.Max(scoreOriginal, scoreCorrected));
            }

            return best;
        }

        private static float ScoreAlias(string normalizedLine, string normalizedAlias)
        {
            var lineTokens = normalizedLine.Split(' ');
            var aliasTokens = normalizedAlias.Split(' ');
            var aliasTokenCount = aliasTokens.Length;
            var bestDistanceScore = NormalizedLevenshtein(normalizedLine, normalizedAlias);

            if (lineTokens.Length >= aliasTokenCount)
            {
                for (var start = 0; start <= lineTokens.Length - aliasTokenCount; start++)
                {
                    var candidate = string.Join(" ", lineTokens, start, aliasTokenCount);
                    bestDistanceScore = Mathf.Max(bestDistanceScore, NormalizedLevenshtein(candidate, normalizedAlias));
                }
            }

            var overlap = TokenOverlap(lineTokens, aliasTokens);
            return Mathf.Max(bestDistanceScore, overlap);
        }

        private static bool ContainsWholePhrase(string normalizedLine, string normalizedAlias)
        {
            return normalizedLine.StartsWith(normalizedAlias + " ", StringComparison.Ordinal)
                || normalizedLine.EndsWith(" " + normalizedAlias, StringComparison.Ordinal)
                || normalizedLine.Contains(" " + normalizedAlias + " ");
        }

        private static float TokenOverlap(string[] lineTokens, string[] aliasTokens)
        {
            if (aliasTokens.Length == 0)
            {
                return 0f;
            }

            var lineSet = new HashSet<string>(lineTokens, StringComparer.Ordinal);
            var hits = 0;

            foreach (var token in aliasTokens)
            {
                if (lineSet.Contains(token))
                {
                    hits++;
                }
            }

            return hits / (float)aliasTokens.Length;
        }

        private static float NormalizedLevenshtein(string left, string right)
        {
            if (left == right)
            {
                return 1f;
            }

            if (left.Length == 0 || right.Length == 0)
            {
                return 0f;
            }

            var distance = LevenshteinDistance(left, right);
            var maxLength = Mathf.Max(left.Length, right.Length);
            return 1f - distance / (float)maxLength;
        }

        private static int LevenshteinDistance(string left, string right)
        {
            var previous = new int[right.Length + 1];
            var current = new int[right.Length + 1];

            for (var column = 0; column <= right.Length; column++)
            {
                previous[column] = column;
            }

            for (var row = 1; row <= left.Length; row++)
            {
                current[0] = row;

                for (var column = 1; column <= right.Length; column++)
                {
                    var substitutionCost = left[row - 1] == right[column - 1] ? 0 : 1;
                    current[column] = Math.Min(
                        Math.Min(current[column - 1] + 1, previous[column] + 1),
                        previous[column - 1] + substitutionCost);
                }

                var swap = previous;
                previous = current;
                current = swap;
            }

            return previous[right.Length];
        }
    }
}
