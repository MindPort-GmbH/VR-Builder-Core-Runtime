using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One entry of a file's <c>ids</c> table that survived the file's checks (spec section 5.3): a slug and the GUID it names.
    /// Immutable.
    /// </summary>
    internal sealed class PefRawTableEntry
    {
        /// <summary>
        /// Creates the entry.
        /// </summary>
        /// <param name="slug">The slug, valid under the slug grammar.</param>
        /// <param name="guid">The GUID the slug names.</param>
        /// <param name="path">The location of the entry, such as <c>ids["move-the-part"]</c>.</param>
        /// <param name="line">The 1-based line of the entry.</param>
        /// <param name="column">The 1-based column of the entry's value.</param>
        /// <exception cref="ArgumentNullException">The slug or the path is null.</exception>
        internal PefRawTableEntry(string slug, Guid guid, string path, int line, int column)
        {
            Slug = slug ?? throw new ArgumentNullException(nameof(slug));
            Guid = guid;
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Line = line;
            Column = column;
        }

        /// <summary>
        /// The slug.
        /// </summary>
        public string Slug { get; }

        /// <summary>
        /// The GUID the slug names.
        /// </summary>
        public Guid Guid { get; }

        /// <summary>
        /// The location of the entry in the file.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// The 1-based line of the entry.
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// The 1-based column of the entry's value.
        /// </summary>
        public int Column { get; }
    }
}
