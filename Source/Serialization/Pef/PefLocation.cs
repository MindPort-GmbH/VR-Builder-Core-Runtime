using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A place in a pef process: a file name and, where one exists, a path inside that file (spec section 14.1). Used for the
    /// related places of a diagnostic, such as the other occurrences of a duplicate GUID. Immutable.
    /// </summary>
    internal sealed class PefLocation
    {
        /// <summary>
        /// Creates the location.
        /// </summary>
        /// <param name="fileName">The plain file name, as listed in the root's <c>parts</c> or the root's own name.</param>
        /// <param name="path">The path inside the file, or null for the file itself.</param>
        /// <exception cref="ArgumentNullException">The file name is null.</exception>
        public PefLocation(string fileName, string path)
        {
            FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
            Path = path;
        }

        /// <summary>
        /// The plain file name.
        /// </summary>
        public string FileName { get; }

        /// <summary>
        /// The path inside the file, or null.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Text such as <c>Gym.mech.yaml at process.chapters[0]</c>, or just the file name.
        /// </summary>
        public override string ToString()
        {
            return Path == null ? FileName : FileName + " at " + Path;
        }
    }
}
