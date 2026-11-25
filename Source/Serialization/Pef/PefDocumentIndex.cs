using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// An immutable snapshot of a document's GUIDs: the entity for each GUID, its parent, and the GUIDs that occur more than
    /// once. It is built by <see cref="PefDocument.BuildIndex"/> and does not follow later edits; build a new one after an edit.
    /// Where a GUID occurs more than once, <see cref="Find"/> and <see cref="Parent"/> give the first occurrence in tree order.
    /// </summary>
    internal sealed class PefDocumentIndex
    {
        private readonly Dictionary<Guid, Entry> entries;
        private readonly IReadOnlyList<Guid> duplicates;

        internal PefDocumentIndex(Dictionary<Guid, Entry> entries, IReadOnlyList<Guid> duplicates)
        {
            this.entries = entries;
            this.duplicates = duplicates;
        }

        /// <summary>
        /// The number of distinct GUIDs in the snapshot.
        /// </summary>
        public int Count => entries.Count;

        /// <summary>
        /// The GUIDs that occur more than once, each once, in the order their second occurrence is met in tree order.
        /// </summary>
        public IReadOnlyList<Guid> DuplicateGuids => duplicates;

        /// <summary>
        /// The entity with the GUID, or null when there is none.
        /// </summary>
        public PefEntity Find(Guid guid)
        {
            return entries.TryGetValue(guid, out var entry) ? entry.Entity : null;
        }

        /// <summary>
        /// The parent of the entity with the GUID. Null for the process, for an unplaced definition, and for a GUID that is not there.
        /// </summary>
        public PefEntity Parent(Guid guid)
        {
            return entries.TryGetValue(guid, out var entry) ? entry.Parent : null;
        }

        /// <summary>
        /// One indexed entity and its parent.
        /// </summary>
        internal sealed class Entry
        {
            /// <summary>
            /// Creates the entry.
            /// </summary>
            public Entry(PefEntity entity, PefEntity parent)
            {
                Entity = entity;
                Parent = parent;
            }

            /// <summary>
            /// The entity.
            /// </summary>
            public PefEntity Entity { get; }

            /// <summary>
            /// The parent, or null.
            /// </summary>
            public PefEntity Parent { get; }
        }
    }
}
