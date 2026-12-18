using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One item of a child list in a mechanics file (spec section 8.2): either an in-place entity, or an include that places a
    /// definition there. An include is kept as the key it names (a slug, or lower-case GUID text); whether the key names a definition
    /// is decided when the files are joined. Immutable.
    /// </summary>
    internal sealed class PefRawChild
    {
        /// <summary>
        /// An in-place child.
        /// </summary>
        /// <exception cref="ArgumentNullException">The entity is null.</exception>
        internal PefRawChild(PefRawEntity entity)
        {
            Entity = entity ?? throw new ArgumentNullException(nameof(entity));
            Path = entity.Path;
            Line = entity.Line;
            Column = entity.Column;
        }

        /// <summary>
        /// An include.
        /// </summary>
        /// <param name="includeKey">The key after the <c>@</c>: a slug, or lower-case GUID text.</param>
        /// <param name="path">The location of the include in the file.</param>
        /// <param name="line">The 1-based line of the include.</param>
        /// <param name="column">The 1-based column of the include.</param>
        /// <exception cref="ArgumentNullException">The key or the path is null.</exception>
        internal PefRawChild(string includeKey, string path, int line, int column)
        {
            IncludeKey = includeKey ?? throw new ArgumentNullException(nameof(includeKey));
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Line = line;
            Column = column;
        }

        /// <summary>
        /// The in-place entity, or null for an include.
        /// </summary>
        public PefRawEntity Entity { get; }

        /// <summary>
        /// The key of the include, without the <c>@</c>, or null for an in-place entity.
        /// </summary>
        public string IncludeKey { get; }

        /// <summary>
        /// True for an include.
        /// </summary>
        public bool IsInclude => IncludeKey != null;

        /// <summary>
        /// The location in the file: the entity's path, or the include's own path.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// The 1-based line.
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// The 1-based column.
        /// </summary>
        public int Column { get; }
    }
}
