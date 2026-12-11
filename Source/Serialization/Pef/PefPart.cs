using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One entry of the root's <c>parts</c> list (spec section 9.2), kept in order. A part that is unreadable or has a bad name
    /// stays listed (spec section 15, requirement R20). Immutable.
    /// </summary>
    internal sealed class PefPart
    {
        /// <summary>
        /// Creates the entry.
        /// </summary>
        /// <param name="fileName">The plain file name as listed, compared exactly.</param>
        /// <param name="status">Whether the part loaded, failed (any error), or has a bad name.</param>
        /// <exception cref="ArgumentNullException">The file name is null.</exception>
        public PefPart(string fileName, PefPartStatus status)
        {
            FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
            Status = status;
        }

        /// <summary>
        /// The file name as listed in <c>parts</c>, compared exactly.
        /// </summary>
        public string FileName { get; }

        /// <summary>
        /// Whether the part loaded, failed, or has a bad name.
        /// </summary>
        public PefPartStatus Status { get; }

        /// <summary>
        /// True only for a loaded part. A part that failed or has a bad name is never treated as empty and removable (W11): it
        /// stays in <c>parts</c> and its file is not written.
        /// </summary>
        public bool MayBeRemovedWhenEmpty => Status == PefPartStatus.Loaded;
    }
}
