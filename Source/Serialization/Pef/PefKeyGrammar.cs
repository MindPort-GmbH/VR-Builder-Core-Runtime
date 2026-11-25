using System;
using System.Text.RegularExpressions;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The grammar of keys and includes (spec sections 5.2 and 8.2): slugs, GUIDs in the text form of section 5.2, and an include
    /// <c>"@" key</c>. A slug never has the shape of a GUID. Upper-case GUID text is accepted and read as the same GUID.
    /// </summary>
    internal static class PefKeyGrammar
    {
        private static readonly Regex SlugPattern = new Regex("^[a-z0-9][a-z0-9.\\-]*\\z", RegexOptions.CultureInvariant);

        private static readonly Regex GuidPattern = new Regex(
            "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\\z",
            RegexOptions.CultureInvariant);

        /// <summary>
        /// True when the text has the shape of a GUID (spec section 5.2), in either case.
        /// </summary>
        public static bool IsGuidShape(string text)
        {
            return text != null && GuidPattern.IsMatch(text);
        }

        /// <summary>
        /// True when the text is a slug: it matches the slug grammar and does not have the shape of a GUID.
        /// </summary>
        public static bool IsSlug(string text)
        {
            return text != null && SlugPattern.IsMatch(text) && !IsGuidShape(text);
        }

        /// <summary>
        /// Parses GUID text in either case. Braces, spaces and other forms are refused.
        /// </summary>
        public static bool TryParseGuid(string text, out Guid guid)
        {
            if (!IsGuidShape(text))
            {
                guid = Guid.Empty;
                return false;
            }

            guid = Guid.ParseExact(text, "D");
            return true;
        }

        /// <summary>
        /// Reads an include string <c>"@" key</c> (spec section 8.2). The key is returned as a slug, or as lower-case GUID text.
        /// </summary>
        public static bool TryParseInclude(string text, out string key)
        {
            key = null;
            if (text == null || text.Length < 2 || text[0] != '@')
            {
                return false;
            }

            var rest = text.Substring(1);
            if (IsSlug(rest))
            {
                key = rest;
                return true;
            }

            if (IsGuidShape(rest))
            {
                key = rest.ToLowerInvariant();
                return true;
            }

            return false;
        }
    }
}
