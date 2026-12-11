using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The file an entity was written in: the root, or a named part (spec section 9). Compares by value.
    /// The root's own file name is not stored; the root is known by <see cref="IsRoot"/>.
    /// </summary>
    internal sealed class PefFileLocation : IEquatable<PefFileLocation>
    {
        private static readonly PefFileLocation RootLocation = new PefFileLocation(true, null);

        private PefFileLocation(bool isRoot, string partName)
        {
            IsRoot = isRoot;
            PartName = partName;
        }

        /// <summary>
        /// The root file.
        /// </summary>
        public static PefFileLocation Root => RootLocation;

        /// <summary>
        /// A part, by the file name as listed in the root's <c>parts</c>.
        /// </summary>
        /// <exception cref="ArgumentException">The name is null or empty.</exception>
        public static PefFileLocation Part(string partName)
        {
            if (string.IsNullOrEmpty(partName))
            {
                throw new ArgumentException("A part needs a file name.", nameof(partName));
            }

            return new PefFileLocation(false, partName);
        }

        /// <summary>
        /// True for the root file.
        /// </summary>
        public bool IsRoot { get; }

        /// <summary>
        /// The part's file name, or null for the root.
        /// </summary>
        public string PartName { get; }

        /// <inheritdoc />
        public bool Equals(PefFileLocation other)
        {
            return other != null && IsRoot == other.IsRoot && PartName == other.PartName;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return Equals(obj as PefFileLocation);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            return IsRoot ? 1 : PartName.GetHashCode();
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return IsRoot ? "root" : PartName;
        }
    }
}
