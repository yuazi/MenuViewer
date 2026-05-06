using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MenuViewer.Food
{
    public static class FoodTextNormalizer
    {
        private static readonly Regex PricePattern = new Regex(@"(?:[$€£]\s*)?\b\d{1,3}(?:[.,]\d{2})\b");
        private static readonly Regex PunctuationPattern = new Regex(@"[^\p{L}\p{Nd}\s]");
        private static readonly Regex WhitespacePattern = new Regex(@"\s+");

        // OCR confusion pairs: what OCR produces → what it should be.
        // Applied to already-normalized (lowercase, no punctuation) text to generate an
        // alternative candidate form. FoodMatcher scores both raw and corrected and keeps
        // whichever is higher, so false substitutions are harmless.
        private static readonly (string From, string To)[] OcrConfusions =
        {
            ("rn", "m"),  // printed 'm' OCR'd as 'rn'  (e.g. "rnushroom" → "mushroom")
            ("vv", "w"),  // printed 'w' OCR'd as 'vv'  (e.g. "vvater" → "water")
            ("cl", "d"),  // printed 'd' OCR'd as 'cl'  (e.g. "cluck" → "duck")
            ("0", "o"),   // digit zero for letter oh    (e.g. "c0ffee" → "coffee")
            ("1", "l"),   // digit one for lowercase L   (e.g. "1emon" → "lemon")
        };

        public static string Normalize(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText))
            {
                return string.Empty;
            }

            var withoutPrices = PricePattern.Replace(rawText, " ");
            var lower = withoutPrices.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(lower.Length);

            foreach (var character in lower)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(character);
                }
            }

            var withoutPunctuation = PunctuationPattern.Replace(builder.ToString(), " ");
            return WhitespacePattern.Replace(withoutPunctuation, " ").Trim();
        }

        /// <summary>
        /// Returns a confusion-corrected alternative of an already-normalized string.
        /// The result equals the input when no confusion patterns are present.
        /// Callers should score both the raw and corrected forms and use the maximum.
        /// </summary>
        public static string ApplyOcrConfusions(string normalized)
        {
            if (string.IsNullOrEmpty(normalized))
            {
                return normalized;
            }

            var result = normalized;
            foreach (var (from, to) in OcrConfusions)
            {
                result = result.Replace(from, to);
            }

            return result;
        }

        public static bool IsLikelyDescription(string rawText)
        {
            var normalized = Normalize(rawText);

            if (normalized.Length == 0)
            {
                return true;
            }

            var words = normalized.Split(' ');
            return words.Length > 8 || normalized.Length > 72;
        }
    }
}
