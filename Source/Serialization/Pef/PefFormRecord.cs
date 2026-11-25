using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// What a file keeps that the model does not hold (spec sections 5.4, 8.1, 9 and 13.3): per GUID the slug or none, the form, and
    /// for a definition its file; the ordered parts with their status; and nothing else. Whether the process is an include is not
    /// stored: it is the form of the process's own entry (<see cref="ProcessIsInclude"/>). Parameter order lives in
    /// <see cref="PefNode"/> itself.
    /// The record is changed with the document: use <see cref="PefDocument.RemoveSubtree"/> to remove an entity and its records.
    /// </summary>
    internal sealed class PefFormRecord
    {
        private readonly Dictionary<Guid, PefFormEntry> entries = new Dictionary<Guid, PefFormEntry>();

        /// <summary>
        /// The parts of the root, in the order they are listed.
        /// </summary>
        public List<PefPart> Parts { get; } = new List<PefPart>();

        /// <summary>
        /// The number of GUIDs with a record.
        /// </summary>
        public int Count => entries.Count;

        /// <summary>
        /// Every record, sorted by the lower-case GUID text, so the order does not depend on the order of edits.
        /// </summary>
        public IEnumerable<KeyValuePair<Guid, PefFormEntry>> Entries =>
            entries.OrderBy(pair => pair.Key.ToString("D"), StringComparer.Ordinal).ToList();

        /// <summary>
        /// Sets the record of a GUID, replacing an earlier one.
        /// </summary>
        /// <param name="guid">The entity's GUID. Guid.Empty is an ordinary key.</param>
        /// <param name="slug">The stored slug, or null when there is none.</param>
        /// <param name="form">In place or definition.</param>
        /// <param name="file">The file of a definition (null for an in-place entity; see <see cref="PefFormEntry"/>).</param>
        public void Set(Guid guid, string slug, PefForm form, PefFileLocation file)
        {
            entries[guid] = new PefFormEntry(slug, form, file);
        }

        /// <summary>
        /// Looks up the record of a GUID.
        /// </summary>
        public bool TryGet(Guid guid, out PefFormEntry entry)
        {
            return entries.TryGetValue(guid, out entry);
        }

        /// <summary>
        /// Removes the record of one GUID. Returns false when there was none. To remove an entity with its subtree, use
        /// <see cref="PefDocument.RemoveSubtree"/>.
        /// </summary>
        public bool Remove(Guid guid)
        {
            return entries.Remove(guid);
        }

        /// <summary>
        /// True when the process's own entry is a definition, so the root holds <c>process: "@key"</c>. False when it is in place or
        /// has no entry.
        /// </summary>
        public bool ProcessIsInclude(Guid processGuid)
        {
            return TryGet(processGuid, out var entry) && entry.Form == PefForm.Definition;
        }

        /// <summary>
        /// A deep copy: records, parts. Changing the copy does not change this record.
        /// </summary>
        public PefFormRecord Clone()
        {
            var copy = new PefFormRecord();
            foreach (var pair in entries)
            {
                copy.entries.Add(pair.Key, pair.Value);
            }

            foreach (var part in Parts)
            {
                copy.Parts.Add(new PefPart(part.FileName, part.Status));
            }

            return copy;
        }
    }
}
