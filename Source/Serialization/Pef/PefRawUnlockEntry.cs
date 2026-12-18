using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One entry of a step's <c>unlock</c> list, as read from one file (spec section 10.4). It is not an entity and has no GUID.
    /// Both <c>objects</c> and <c>properties</c> were present and well-typed; the reader drops entries that are not.
    /// Scene references stay text (section 6.3, path references section 6.4); property type keys stay as written.
    /// </summary>
    internal sealed class PefRawUnlockEntry
    {
        /// <summary>
        /// Creates the entry.
        /// </summary>
        /// <param name="path">The location of the entry in the file.</param>
        /// <param name="line">The 1-based line of the entry.</param>
        /// <param name="column">The 1-based column of the entry.</param>
        /// <exception cref="ArgumentNullException">The path is null.</exception>
        internal PefRawUnlockEntry(string path, int line, int column)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Line = line;
            Column = column;
        }

        /// <summary>
        /// The scene references as written, in file order.
        /// </summary>
        public List<string> Objects { get; } = new List<string>();

        /// <summary>
        /// The lockable property type keys as written, in file order.
        /// </summary>
        public List<string> Properties { get; } = new List<string>();

        /// <summary>
        /// The location of the entry in the file.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// The 1-based line of the entry.
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// The 1-based column of the entry.
        /// </summary>
        public int Column { get; }
    }
}
