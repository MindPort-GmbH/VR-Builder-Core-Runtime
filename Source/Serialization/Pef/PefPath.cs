using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Builds the location paths of diagnostics (spec section 14.1), such as <c>process.chapters[1].steps[0].name</c>.
    /// A key that is a simple identifier is written with a dot; any other key is quoted in brackets with
    /// <c>\"</c> and <c>\\</c> escaped, so <c>["a.b"]</c> is one key and never reads as <c>a</c> then <c>b</c>.
    /// </summary>
    internal static class PefPath
    {
        private static readonly Regex SimpleIdentifier = new Regex("^[A-Za-z_][A-Za-z0-9_]*\\z", RegexOptions.CultureInvariant);

        /// <summary>
        /// Appends a key to a path. A null or empty <paramref name="parent"/> makes a root key.
        /// </summary>
        /// <exception cref="ArgumentNullException">The key is null.</exception>
        public static string Key(string parent, string key)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            if (SimpleIdentifier.IsMatch(key))
            {
                return string.IsNullOrEmpty(parent) ? key : parent + "." + key;
            }

            return (parent ?? string.Empty) + "[\"" + Escape(key) + "\"]";
        }

        /// <summary>
        /// Appends a list position, written in brackets, to a path. A null or empty <paramref name="parent"/> makes a root index.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
        public static string Index(string parent, int index)
        {
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "A list position is never negative.");
            }

            return (parent ?? string.Empty) + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
        }

        private static string Escape(string key)
        {
            var text = new StringBuilder(key.Length);
            foreach (var character in key)
            {
                if (character == '\\' || character == '"')
                {
                    text.Append('\\');
                }

                text.Append(character);
            }

            return text.ToString();
        }
    }
}
