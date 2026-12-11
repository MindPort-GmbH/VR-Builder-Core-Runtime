using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One entity of the process as the join sees it: a surviving entity of one of the files, with the decisions the join made about it.
    /// Internal to the join. <see cref="Slug"/> and <see cref="FinalGuid"/> are the values the model gets.
    /// </summary>
    internal sealed class PefJoinEntity
    {
        /// <summary>
        /// Creates the join entry of a raw entity.
        /// </summary>
        /// <param name="raw">The entity as its file wrote it.</param>
        /// <param name="sourceFile">The file the entity is in.</param>
        /// <param name="fileIndex">The file's position in reading order, root first.</param>
        /// <param name="order">The entity's position in reading order across all files.</param>
        internal PefJoinEntity(PefRawEntity raw, PefRawFile sourceFile, int fileIndex, int order)
        {
            Raw = raw ?? throw new ArgumentNullException(nameof(raw));
            SourceFile = sourceFile ?? throw new ArgumentNullException(nameof(sourceFile));
            FileIndex = fileIndex;
            Order = order;
        }

        /// <summary>
        /// The entity as its file wrote it: links, parameters and the raw entity's lists.
        /// </summary>
        public PefRawEntity Raw { get; }

        /// <summary>
        /// The file the entity is written in.
        /// </summary>
        public PefRawFile SourceFile { get; }

        /// <summary>
        /// The file's position in reading order: 0 for the root, then the parts in the order of <c>parts</c>.
        /// </summary>
        public int FileIndex { get; }

        /// <summary>
        /// The position of the entity in reading order across the process: files in order, each file top to bottom.
        /// </summary>
        public int Order { get; }

        /// <summary>
        /// The kind of the entity.
        /// </summary>
        public PefEntityKind Kind => Raw.Kind;

        /// <summary>
        /// True for a top-level definition, and for the process block of a part.
        /// </summary>
        public bool IsDefinition => Raw.IsDefinition;

        /// <summary>
        /// The plain name of the file the entity is written in.
        /// </summary>
        public string FileName => SourceFile.FileName;

        /// <summary>
        /// The location in the file.
        /// </summary>
        public string Path => Raw.Path;

        /// <summary>
        /// The 1-based line of the entity.
        /// </summary>
        public int Line => Raw.Line;

        /// <summary>
        /// The 1-based column of the entity.
        /// </summary>
        public int Column => Raw.Column;

        /// <summary>
        /// The slug as the file wrote it, even when the entity lost it to a duplicate. Null for an entity written with an <c>id</c>.
        /// </summary>
        public string SlugAsWritten => Raw.Slug;

        /// <summary>
        /// True when the entity lost its slug to an earlier entity of the process (DuplicateSlug, requirement W15).
        /// </summary>
        public bool LostSlug { get; set; }

        /// <summary>
        /// The GUID the entity brings to the uniqueness check, before any regeneration. Null when it has none of its own (requirement W16).
        /// </summary>
        public Guid? OwnGuid { get; set; }

        /// <summary>
        /// True when the entity gets a new GUID under requirement W16.
        /// </summary>
        public bool NeedsNewGuid { get; set; }

        /// <summary>
        /// The GUID of the entity in the model: <see cref="OwnGuid"/>, or the regenerated one.
        /// </summary>
        public Guid FinalGuid { get; set; }

        /// <summary>
        /// True when the entity is dropped by the join: a second process, a process that is not included, or a definition on a cycle.
        /// </summary>
        public bool Dropped { get; set; }

        /// <summary>
        /// The position of the entity among the entities of its own file that carry the same GUID as read, counted from 0. Used as the
        /// occurrence index of the deterministic GUID (W24b): entities of other files do not move it.
        /// </summary>
        public int FileOccurrence { get; set; }

        /// <summary>
        /// The final GUID of the nearest chapter above the entity in the model, or null when there is none. Set by the builder.
        /// </summary>
        public Guid? EnclosingChapterGuid { get; set; }

        /// <summary>
        /// The final GUID of the nearest behaviour above the entity in the model, or null when there is none. Set by the builder.
        /// </summary>
        public Guid? EnclosingBehaviorGuid { get; set; }

        /// <summary>
        /// The model parent of the entity: the chapter, step, behaviour or process that holds it, by placement or in place. Null for an
        /// unplaced definition. Set by the reference step (task 2.4).
        /// </summary>
        public PefJoinEntity Parent { get; internal set; }

        /// <summary>
        /// The pre-order number of the entity in the model walk (task 2.4). The entities of its subtree have numbers from this one to
        /// <see cref="ModelPost"/>.
        /// </summary>
        public int ModelPre { get; internal set; }

        /// <summary>
        /// The largest pre-order number in the entity's subtree in the model (task 2.4).
        /// </summary>
        public int ModelPost { get; internal set; }

        /// <summary>
        /// True when the entity is in the loaded model: in the tree of the kept process, or an unplaced definition that is kept. Set by
        /// the reference step (task 2.4). Dropped entities and everything inside them are not in the model.
        /// </summary>
        public bool InModel { get; internal set; }

        /// <summary>
        /// The final GUID a link of this entity resolves to (<c>startChapter</c>, <c>startStep</c> or <c>to</c>), or null when the entity
        /// has no link or the link was left out. Set by the reference step (task 2.4).
        /// </summary>
        public Guid? ResolvedLink { get; internal set; }

        /// <summary>
        /// The parameters of a behaviour or condition in the model, with every entity reference resolved to a GUID and removed entries
        /// left out (spec sections 6.2 and 14.1 step 5). Null for the other kinds and for entities not in the model. Set by the
        /// reference step (task 2.4).
        /// </summary>
        public PefNode ResolvedParams { get; internal set; }

        /// <summary>
        /// The slug the entity keeps in the model, or null when it has none.
        /// </summary>
        public string Slug => LostSlug ? null : Raw.Slug;

        /// <summary>
        /// The form the entity has in its file: a definition or in place.
        /// </summary>
        public PefForm Form => IsDefinition ? PefForm.Definition : PefForm.InPlace;
    }

    /// <summary>
    /// One include of the process, resolved by the join (spec section 8.2). Internal to the join.
    /// </summary>
    internal sealed class PefJoinSite
    {
        /// <summary>
        /// Creates the site.
        /// </summary>
        /// <param name="owner">The process or top-level definition whose in-place subtree holds the include.</param>
        /// <param name="childKind">The kind the list of the include holds.</param>
        /// <param name="child">The include as the file wrote it.</param>
        internal PefJoinSite(PefJoinEntity owner, PefEntityKind childKind, PefRawChild child)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            ChildKind = childKind;
            Child = child ?? throw new ArgumentNullException(nameof(child));
        }

        /// <summary>
        /// The process or top-level definition whose in-place subtree holds the include.
        /// </summary>
        public PefJoinEntity Owner { get; }

        /// <summary>
        /// The kind the list of the include holds.
        /// </summary>
        public PefEntityKind ChildKind { get; }

        /// <summary>
        /// The include as the file wrote it.
        /// </summary>
        public PefRawChild Child { get; }

        /// <summary>
        /// The definition the include names. Null when the include names nothing usable (Dangling or NotADefinition). Kept after an
        /// IncludedTwice removal, so it is not null then; check <see cref="Removed"/>.
        /// </summary>
        public PefJoinEntity Target { get; set; }

        /// <summary>
        /// True when the include is removed by a recovery (Dangling, NotADefinition or IncludedTwice). Only a site that is not removed
        /// places its target.
        /// </summary>
        public bool Removed { get; set; }
    }

    /// <summary>
    /// The result of joining the files of a process: the public read result, and the join's entries for later steps (links and
    /// references, requirement W16 and the reader tests).
    /// </summary>
    internal sealed class PefJoinResult
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        internal PefJoinResult(
            PefReadResult result,
            IReadOnlyList<PefJoinEntity> entities,
            IReadOnlyList<PefJoinSite> sites,
            IReadOnlyDictionary<string, List<PefJoinEntity>> carriers)
        {
            Result = result ?? throw new ArgumentNullException(nameof(result));
            Entities = entities ?? throw new ArgumentNullException(nameof(entities));
            Sites = sites ?? throw new ArgumentNullException(nameof(sites));
            carrierIndex = carriers ?? throw new ArgumentNullException(nameof(carriers));
        }

        private static readonly IReadOnlyList<PefJoinEntity> NoCarriers = new PefJoinEntity[0];

        private readonly IReadOnlyDictionary<string, List<PefJoinEntity>> carrierIndex;

        /// <summary>
        /// The entities that match a key in reading order (W18). The key is a slug as written, or a GUID in any case. The carriers of
        /// a slug are every entity that wrote it, including one that lost the slug. The carriers of a GUID are every entity whose GUID as
        /// read is that GUID. An entity that lost its slug and kept its <c>id</c> (W16) is also a carrier of that <c>id</c>; that
        /// <c>id</c> lookup applies only to entities that lost their slug. The index is built once; a lookup does not sort.
        /// </summary>
        /// <returns>The carriers, or an empty list when the key is null or names nothing.</returns>
        public IReadOnlyList<PefJoinEntity> Lookup(string key)
        {
            if (key == null)
            {
                return NoCarriers;
            }

            if (PefKeyGrammar.TryParseGuid(key, out var guid))
            {
                key = guid.ToString("D");
            }

            if (carrierIndex.TryGetValue(key, out var found))
            {
                return found;
            }

            return NoCarriers;
        }

        /// <summary>
        /// The read result that <see cref="PefProcessReader.Read"/> returns.
        /// </summary>
        public PefReadResult Result { get; }

        /// <summary>
        /// Every surviving entity of every file in reading order, including the ones the join dropped (see <see cref="PefJoinEntity.Dropped"/>).
        /// Each keeps its raw entity, so links and parameters stay available for the reference step.
        /// </summary>
        public IReadOnlyList<PefJoinEntity> Entities { get; }

        /// <summary>
        /// Every include of the process in reading order, with the definition it resolved to.
        /// </summary>
        public IReadOnlyList<PefJoinSite> Sites { get; }
    }
}
