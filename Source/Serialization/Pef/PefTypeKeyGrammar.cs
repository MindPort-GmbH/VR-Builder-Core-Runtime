using System.Text.RegularExpressions;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The grammar of type keys (spec section 11.1) and of parameter names (spec section 11.3). Both are ASCII only.
    /// </summary>
    internal static class PefTypeKeyGrammar
    {
        private static readonly Regex TypeKeyPattern = new Regex(
            "^\\[[A-Za-z][A-Za-z0-9]*\\][A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z][A-Za-z0-9_]*)+\\z",
            RegexOptions.CultureInvariant);

        private static readonly Regex ParameterNamePattern = new Regex("^[A-Z][A-Za-z0-9]*\\z", RegexOptions.CultureInvariant);

        /// <summary>
        /// True when the text is a full type key: <c>[tag]Segment.Segment...</c> with at least two segments.
        /// </summary>
        public static bool IsTypeKey(string text)
        {
            return text != null && TypeKeyPattern.IsMatch(text);
        }

        /// <summary>
        /// True when the text is PascalCase: an ASCII capital, then ASCII letters or digits.
        /// </summary>
        public static bool IsParameterName(string text)
        {
            return text != null && ParameterNamePattern.IsMatch(text);
        }
    }
}
