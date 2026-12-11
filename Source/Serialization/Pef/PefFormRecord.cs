using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// What a file keeps that the model does not hold (spec sections 5.4, 8.1, 9 and 13.3): per GUID the slug or none, the form, and
    /// for a definition its file; the ordered parts with their status; and nothing else. Whether the process is an include is not
    /// stored: it is the form of the process's own entry (<see cref="ProcessIsInclude"/>). The process mapping (plan task 3.4) also keeps
    /// what the runtime model cannot hold: the process's start chapter (<see cref="ProcessStartChapter"/>), the parameters of each
    /// behaviour and condition as the file has them (<see cref="SetParameters"/>), and the unlock entries of each step as the file has them
    /// (<see cref="SetUnlock"/>, plan R14), so that their order, their unknown keys and their groups survive a save.
    /// The record is changed with the document: use <see cref="PefDocument.RemoveSubtree"/> to remove an entity and its records.
    /// </summary>
    internal sealed class PefFormRecord
    {
        private readonly Dictionary<Guid, PefFormEntry> entries = new Dictionary<Guid, PefFormEntry>();
        private readonly Dictionary<Guid, PefNode> parameters = new Dictionary<Guid, PefNode>();
        private readonly Dictionary<Guid, PefUnlockRecord> unlocks = new Dictionary<Guid, PefUnlockRecord>();

        /// <summary>
        /// The parts of the root, in the order they are listed.
        /// </summary>
        public List<PefPart> Parts { get; } = new List<PefPart>();

        /// <summary>
        /// The process's <c>startChapter</c> as the file has it, or null when the file has none. The runtime model holds no start chapter
        /// (plan W29), so the mapping keeps the value here.
        /// </summary>
        public Guid? ProcessStartChapter { get; set; }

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
        /// Every GUID that has any kept record: a slug and form, parameters or unlock entries. Sorted by the lower-case GUID text.
        /// </summary>
        public IReadOnlyList<Guid> RecordedGuids =>
            entries.Keys.Concat(parameters.Keys).Concat(unlocks.Keys).Distinct()
                .OrderBy(guid => guid.ToString("D"), StringComparer.Ordinal).ToList();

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
        /// Removes the record of one GUID, with its parameters and unlock entries. Returns false when there was no slug and form record. To
        /// remove an entity with its subtree, use <see cref="PefDocument.RemoveSubtree"/>.
        /// </summary>
        public bool Remove(Guid guid)
        {
            parameters.Remove(guid);
            unlocks.Remove(guid);
            return entries.Remove(guid);
        }

        /// <summary>
        /// Keeps the parameters of a behaviour or condition as the file has them, or as the last save wrote them: the keys in order, with
        /// their values. A copy is kept, so the caller may change its node afterwards.
        /// </summary>
        /// <param name="guid">The GUID of the behaviour or condition.</param>
        /// <param name="parameters">The parameter mapping. Never null.</param>
        public void SetParameters(Guid guid, PefNode parameters)
        {
            if (parameters == null)
            {
                throw new ArgumentNullException(nameof(parameters));
            }

            this.parameters[guid] = PefNodeCopy.Clone(parameters);
        }

        /// <summary>
        /// Gets a copy of the kept parameters of a GUID. Returns false when none are kept.
        /// </summary>
        public bool TryGetParameters(Guid guid, out PefNode parameters)
        {
            if (this.parameters.TryGetValue(guid, out var kept))
            {
                parameters = PefNodeCopy.Clone(kept);
                return true;
            }

            parameters = null;
            return false;
        }

        /// <summary>
        /// Keeps the unlock entries of a step as the file has them, or as the last save wrote them (plan R14), with the GUIDs that the entries
        /// classify as groups. Copies are kept.
        /// </summary>
        /// <param name="step">The GUID of the step.</param>
        /// <param name="entries">The entries in file order. Never null.</param>
        /// <param name="groupGuids">The GUIDs that are groups (<c>GroupsToUnlock</c>) rather than single objects.</param>
        public void SetUnlock(Guid step, IEnumerable<PefUnlockEntry> entries, IEnumerable<Guid> groupGuids)
        {
            if (entries == null)
            {
                throw new ArgumentNullException(nameof(entries));
            }

            unlocks[step] = new PefUnlockRecord(entries.Select(entry => entry.Clone()).ToList(), new HashSet<Guid>(groupGuids ?? Enumerable.Empty<Guid>()));
        }

        /// <summary>
        /// Gets copies of the kept unlock entries of a step and the GUIDs classified as groups. Returns false when none are kept.
        /// </summary>
        public bool TryGetUnlock(Guid step, out List<PefUnlockEntry> entries, out HashSet<Guid> groupGuids)
        {
            if (unlocks.TryGetValue(step, out var kept))
            {
                entries = kept.Entries.Select(entry => entry.Clone()).ToList();
                groupGuids = new HashSet<Guid>(kept.GroupGuids);
                return true;
            }

            entries = null;
            groupGuids = null;
            return false;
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
        /// A deep copy: records, parameters, unlock entries, parts. Changing the copy does not change this record.
        /// </summary>
        public PefFormRecord Clone()
        {
            var copy = new PefFormRecord { ProcessStartChapter = ProcessStartChapter };
            foreach (var pair in entries)
            {
                copy.entries.Add(pair.Key, pair.Value);
            }

            foreach (var pair in parameters)
            {
                copy.parameters.Add(pair.Key, PefNodeCopy.Clone(pair.Value));
            }

            foreach (var pair in unlocks)
            {
                copy.unlocks.Add(pair.Key, new PefUnlockRecord(pair.Value.Entries.Select(entry => entry.Clone()).ToList(), new HashSet<Guid>(pair.Value.GroupGuids)));
            }

            foreach (var part in Parts)
            {
                copy.Parts.Add(new PefPart(part.FileName, part.Status));
            }

            return copy;
        }

        /// <summary>Keeps records of temporarily removed entities so editor Undo can restore their saved form.</summary>
        internal void PreserveMissingRecords(PefFormRecord previous)
        {
            if (previous == null) return;
            PefFormRecord copy = previous.Clone();
            foreach (var pair in copy.entries)
            {
                if (!entries.ContainsKey(pair.Key)) entries.Add(pair.Key, pair.Value);
            }
            foreach (var pair in copy.parameters)
            {
                if (!parameters.ContainsKey(pair.Key)) parameters.Add(pair.Key, pair.Value);
            }
            foreach (var pair in copy.unlocks)
            {
                if (!unlocks.ContainsKey(pair.Key)) unlocks.Add(pair.Key, pair.Value);
            }
            foreach (PefPart part in copy.Parts)
            {
                if (Parts.All(current => current.FileName != part.FileName)) Parts.Add(part);
            }
        }

        /// <summary>
        /// The unlock entries of one step as the file has them, and the GUIDs classified as groups.
        /// </summary>
        private sealed class PefUnlockRecord
        {
            public PefUnlockRecord(List<PefUnlockEntry> entries, HashSet<Guid> groupGuids)
            {
                Entries = entries;
                GroupGuids = groupGuids;
            }

            public List<PefUnlockEntry> Entries { get; }

            public HashSet<Guid> GroupGuids { get; }
        }
    }
}
