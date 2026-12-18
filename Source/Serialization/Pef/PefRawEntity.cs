using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One entity as one mechanics file wrote it (spec sections 5, 7.2 and 8), before any cross-file check or link resolution.
    /// Produced by <see cref="PefFileReader"/>. Only entities that survived the file's own checks are returned: a dropped entity
    /// is gone with everything inside it (spec section 15).
    ///
    /// Links (<see cref="StartChapter"/>, <see cref="StartStep"/>, <see cref="To"/>) and entity references in <see cref="Params"/> are raw
    /// text; they are resolved later (spec section 6). Parameters are kept in file order and never checked.
    /// </summary>
    internal sealed class PefRawEntity
    {
        /// <summary>
        /// Creates the raw entity. The reader fills in the fields it reads.
        /// </summary>
        /// <param name="kind">The kind of the entity.</param>
        /// <param name="location">The file the entity is written in: the root or a named part.</param>
        /// <param name="path">The location in the file, such as <c>process.chapters[1].steps[0]</c>.</param>
        /// <param name="line">The 1-based line of the entity's block.</param>
        /// <param name="column">The 1-based column of the entity's block.</param>
        /// <param name="isDefinition">True when the block sits in a top-level list (or is a process block of a part).</param>
        /// <param name="readingOrder">The position of the entity in the order the reader met it, starting at 0.</param>
        internal PefRawEntity(PefEntityKind kind, PefFileLocation location, string path, int line, int column, bool isDefinition, int readingOrder)
        {
            Kind = kind;
            Location = location ?? throw new ArgumentNullException(nameof(location));
            Path = path;
            Line = line;
            Column = column;
            IsDefinition = isDefinition;
            ReadingOrder = readingOrder;
        }

        /// <summary>
        /// The kind of the entity.
        /// </summary>
        public PefEntityKind Kind { get; }

        /// <summary>
        /// The file the entity is written in: the root, or the part by its listed name.
        /// </summary>
        public PefFileLocation Location { get; }

        /// <summary>
        /// The location in the file as a path such as <c>process.chapters[1].steps[0]</c>.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// The 1-based line of the entity's block.
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// The 1-based column of the entity's block.
        /// </summary>
        public int Column { get; }

        /// <summary>
        /// True when the block is a top-level definition, or the process block of a part. False when it sits in a child list.
        /// </summary>
        public bool IsDefinition { get; }

        /// <summary>
        /// The position of the entity in the order the reader met it in the file, starting at 0.
        /// </summary>
        public int ReadingOrder { get; }

        /// <summary>
        /// The slug as written, or null when the entity is written with an <c>id</c>.
        /// </summary>
        public string Slug { get; internal set; }

        /// <summary>
        /// The GUID of the entity: from its <c>id</c>, or from the file's <c>ids</c> table for a slug. Lower case. Never null on a
        /// surviving entity of <see cref="PefFileReader.Read"/>.
        /// </summary>
        public Guid? Guid { get; internal set; }

        /// <summary>
        /// The GUID written as <c>id</c> on an entity that also has a slug, where spec section 5.1 says the id is ignored. The join
        /// uses it only when the slug is lost to a duplicate (requirement W16). Null when there is no valid id, or no slug.
        /// </summary>
        public Guid? WrittenId { get; internal set; }

        /// <summary>
        /// The name. Empty when the name is absent (for an optional name, or a missing required one that the reader recovers from).
        /// </summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>
        /// The type key of a behaviour or condition (spec section 11.1), as written. Null for the other kinds.
        /// </summary>
        public string Type { get; internal set; }

        /// <summary>
        /// The parameters of a behaviour or condition (spec section 11.3), in file order. Null for the other kinds. Never null for
        /// those kinds: an absent <c>params</c> is an empty mapping.
        /// </summary>
        public PefNode Params { get; internal set; }

        /// <summary>
        /// The raw <c>startChapter</c> link of the process, or the raw <c>startStep</c> link of a chapter. Null when absent.
        /// </summary>
        public string StartLink { get; internal set; }

        /// <summary>
        /// The raw <c>to</c> link of a transition. Null when absent.
        /// </summary>
        public string To { get; internal set; }

        /// <summary>
        /// The raw <c>localizationTable</c> of the process. Null when absent.
        /// </summary>
        public string LocalizationTable { get; internal set; }

        /// <summary>
        /// The raw step <c>kind</c> (spec section 10.3). Null when absent, which is a plain step. An unknown kind is kept as written.
        /// </summary>
        public string StepKind { get; internal set; }

        /// <summary>
        /// The step <c>description</c>. Null when absent.
        /// </summary>
        public string Description { get; internal set; }

        /// <summary>
        /// The child list <c>chapters</c>: of the process, or the sub-chapters a behaviour owns (spec section 8.5). Each item is an
        /// in-place chapter or a raw include.
        /// </summary>
        public List<PefRawChild> Chapters { get; } = new List<PefRawChild>();

        /// <summary>
        /// The child list <c>steps</c> of a chapter. Each item is an in-place step or a raw include.
        /// </summary>
        public List<PefRawChild> Steps { get; } = new List<PefRawChild>();

        /// <summary>
        /// The child list <c>behaviors</c> of a step or a behaviour. Each item is an in-place behaviour or a raw include.
        /// </summary>
        public List<PefRawChild> Behaviors { get; } = new List<PefRawChild>();

        /// <summary>
        /// The child list <c>transitions</c> of a step. Each item is an in-place transition or a raw include.
        /// </summary>
        public List<PefRawChild> Transitions { get; } = new List<PefRawChild>();

        /// <summary>
        /// The child list <c>conditions</c> of a transition. Each item is an in-place condition or a raw include.
        /// </summary>
        public List<PefRawChild> Conditions { get; } = new List<PefRawChild>();

        /// <summary>
        /// The unlock entries of a step (spec section 10.4), in file order. Only entries that survived are here.
        /// </summary>
        public List<PefRawUnlockEntry> Unlock { get; } = new List<PefRawUnlockEntry>();

        /// <summary>
        /// True when the entity was dropped by its own checks or by a missing slug table entry. Dropped entities are removed from the
        /// lists before the file is returned; the flag is only used while the file is read.
        /// </summary>
        internal bool Dropped { get; set; }
    }
}
