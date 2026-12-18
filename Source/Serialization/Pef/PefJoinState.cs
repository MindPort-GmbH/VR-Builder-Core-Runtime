using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Joins the files of one process (spec sections 5.3, 8.2, 9, 14.1 steps 1 to 4 and 7, and requirements W11, W15 to W18 and W24).
    /// Created and run by <see cref="PefProcessReader"/>; the public entry point is there. Everything here is iterative: no recursion
    /// over includes or nesting (W11). Every walk is linear in the number of entities and includes; each repeated slug, GUID or table
    /// GUID is reported once, with all its locations (W24a).
    ///
    /// Order of the work: the root and the parts are read; slugs and GUIDs are checked across the files in reading order (W15, W16);
    /// the process is chosen; the includes are resolved (W18: candidates are the top-level definitions of the list's kind); a
    /// definition included more than once keeps its first include (W24d); cycles drop their members, over the includes that remain;
    /// definitions nothing includes are reported as unplaced.
    /// </summary>
    internal sealed partial class PefJoinState
    {
        private static readonly IReadOnlyList<PefJoinEntity> NoEntities = new PefJoinEntity[0];

        private readonly string rootName;
        private readonly PefReadMode mode;
        private readonly List<PefDiagnostic> diagnostics = new List<PefDiagnostic>();
        private readonly List<PefMessage> messages = new List<PefMessage>();
        private readonly HashSet<string> lossy = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<PefRawFile> files = new List<PefRawFile>();
        private readonly List<PefPart> parts = new List<PefPart>();
        private readonly List<PefJoinEntity> entities = new List<PefJoinEntity>();
        private readonly Dictionary<PefRawEntity, PefJoinEntity> byRaw = new Dictionary<PefRawEntity, PefJoinEntity>();
        private readonly Dictionary<string, List<PefJoinEntity>> bySlug = new Dictionary<string, List<PefJoinEntity>>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<PefJoinEntity>> carriers = new Dictionary<string, List<PefJoinEntity>>(StringComparer.Ordinal);
        private readonly Dictionary<PefRawChild, PefJoinSite> placementByChild = new Dictionary<PefRawChild, PefJoinSite>();
        private readonly HashSet<PefJoinEntity> placed = new HashSet<PefJoinEntity>();
        private List<PefJoinSite> sites = new List<PefJoinSite>();
        private PefRawFile root;
        private PefJoinEntity keptProcess;

        /// <summary>
        /// Creates the state for one read.
        /// </summary>
        /// <exception cref="ArgumentNullException">The root file name is null.</exception>
        internal PefJoinState(string rootFileName, PefReadMode mode)
        {
            rootName = rootFileName ?? throw new ArgumentNullException(nameof(rootFileName));
            this.mode = mode;
        }

        /// <summary>
        /// The process the join kept, or null when there is none.
        /// </summary>
        internal PefJoinEntity KeptProcess => keptProcess;

        /// <summary>
        /// The listed parts with their status, in the order of <c>parts</c>.
        /// </summary>
        internal IReadOnlyList<PefPart> Parts => parts;

        /// <summary>
        /// Every surviving entity in reading order.
        /// </summary>
        internal IReadOnlyList<PefJoinEntity> Entities => entities;

        /// <summary>
        /// The join entry of a raw entity of one of the loaded files.
        /// </summary>
        internal PefJoinEntity EntityOf(PefRawEntity raw)
        {
            return byRaw[raw];
        }

        /// <summary>
        /// The live include that places a child, when the child is an include and it survived the join.
        /// </summary>
        internal bool TryGetPlacement(PefRawChild child, out PefJoinSite site)
        {
            return placementByChild.TryGetValue(child, out site);
        }

        /// <summary>
        /// True when a definition is nobody's child: it is kept as an unplaced definition.
        /// </summary>
        internal bool IsUnplaced(PefJoinEntity entity)
        {
            return entity.IsDefinition && entity.Kind != PefEntityKind.Process && !entity.Dropped && !placed.Contains(entity);
        }

        /// <summary>
        /// The carriers of a key: the entities that wrote a slug, or a GUID (any case), in reading order. Looked up in the index built
        /// by the join; see <see cref="PefJoinResult.Lookup"/>.
        /// </summary>
        internal IReadOnlyList<PefJoinEntity> Lookup(string key)
        {
            return LookupIn(carriers, key);
        }

        /// <summary>
        /// Runs the join over the root's bytes and the parts that <paramref name="loadPart"/> returns.
        /// </summary>
        internal PefJoinResult Run(byte[] rootBytes, Func<string, byte[]> loadPart)
        {
            var rootRead = PefFileReader.Read(rootName, rootBytes, PefFileRole.Root);
            AddFileDiagnostics(rootRead);
            if (rootRead.IsFatal)
            {
                return Finish();
            }

            root = rootRead;
            files.Add(rootRead);

            LoadParts(loadPart);
            IndexEntities();
            CheckUniqueness();
            ResolveProcess();
            CollectSites();
            ResolveSites();
            CheckIncludedTwice();
            DropCycles();
            FindPlacements();
            ResolveReferences();
            return Finish();
        }

        private PefJoinResult Finish()
        {
            PefDocument document = null;
            PefFormRecord form = null;
            var hasErrors = diagnostics.Any(diagnostic => diagnostic.IsError);
            if (root != null && keptProcess != null && !(mode == PefReadMode.Strict && hasErrors))
            {
                PefProcessBuilder.Build(this, out document, out form);
            }

            var lossyFiles = files.Select(file => file.FileName).Where(lossy.Contains).ToList();
            var result = new PefReadResult(mode, rootName, document, form, diagnostics, messages, lossyFiles);
            return new PefJoinResult(result, entities, sites, carriers);
        }

        private void LoadParts(Func<string, byte[]> loadPart)
        {
            var listed = new HashSet<string>(StringComparer.Ordinal) { rootName };
            for (var i = 0; i < root.Parts.Count; i++)
            {
                var name = root.Parts[i];
                var path = PefPath.Index("parts", i);

                if (!IsPlainName(name))
                {
                    AddDiagnostic(
                        PefDiagnosticKind.PartUnreadable,
                        rootName,
                        path,
                        "The part name is not a legal file name of the root's folder (empty, a path, a drive, NUL, or '.' or '..'); "
                        + "the part counts as empty.",
                        null,
                        null);
                    parts.Add(new PefPart(name, PefPartStatus.BadName));
                    continue;
                }

                if (!listed.Add(name))
                {
                    AddDiagnostic(
                        PefDiagnosticKind.DuplicatePart,
                        rootName,
                        path,
                        "The part '" + name + "' is listed more than once, or the root lists itself; the repeat is ignored.",
                        null,
                        null);
                    continue;
                }

                var bytes = ReadPart(loadPart, name);
                if (bytes == null)
                {
                    AddDiagnostic(
                        PefDiagnosticKind.PartUnreadable,
                        rootName,
                        path,
                        "The part '" + name + "' is missing or cannot be read; it counts as empty and stays listed.",
                        null,
                        null);
                    parts.Add(new PefPart(name, PefPartStatus.Unreadable));
                    continue;
                }

                var part = PefFileReader.Read(name, bytes, PefFileRole.Part);
                AddFileDiagnostics(part);
                if (part.IsFatal)
                {
                    parts.Add(new PefPart(name, PefPartStatus.Unreadable));
                    continue;
                }

                files.Add(part);
                parts.Add(new PefPart(name, PefPartStatus.Loaded));
            }
        }

        private static byte[] ReadPart(Func<string, byte[]> loadPart, string name)
        {
            try
            {
                return loadPart(name);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// A legal part name (spec section 9.2, requirement W24c): not empty, not <c>.</c> or <c>..</c>, and no <c>/</c>, <c>\</c>,
        /// <c>:</c> or NUL. Other dots are legal, so <c>a..b.yaml</c> is a legal name.
        /// </summary>
        internal static bool IsPlainName(string name)
        {
            if (string.IsNullOrEmpty(name) || name == "." || name == "..")
            {
                return false;
            }

            return name.IndexOfAny(new[] { '/', '\\', ':', '\0' }) < 0;
        }

        private void IndexEntities()
        {
            for (var fileIndex = 0; fileIndex < files.Count; fileIndex++)
            {
                var file = files[fileIndex];
                var ordered = file.Entities.OrderBy(entity => entity.Line).ThenBy(entity => entity.Column).ToList();
                foreach (var raw in ordered)
                {
                    var entity = new PefJoinEntity(raw, file, fileIndex, entities.Count);
                    entities.Add(entity);
                    byRaw[raw] = entity;
                }
            }

            // The occurrence index of an entity's GUID counts within its own file only (W24b): other files do not shift it.
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var entity in entities)
            {
                if (entity.SlugAsWritten != null)
                {
                    Bucket(bySlug, entity.SlugAsWritten).Add(entity);
                }

                if (entity.Raw.Guid.HasValue)
                {
                    var key = FileKey(entity.FileIndex, entity.Raw.Guid.Value.ToString("D"));
                    occurrences.TryGetValue(key, out var count);
                    entity.FileOccurrence = count;
                    occurrences[key] = count + 1;
                }
            }
        }

        /// <summary>
        /// Checks slugs and GUIDs across the files (spec section 14.1 step 3, requirements W15, W16 and W24). The first entity in reading
        /// order keeps a slug or a GUID. Each repeated slug, GUID and table GUID is reported once, at its first later occurrence, and
        /// lists every location. A later entity keeps its entity and gets a regenerated GUID where it has no GUID of its own.
        /// </summary>
        private void CheckUniqueness()
        {
            // Slugs. The first carrier in reading order keeps the slug (W15). Within a file, the first carrier of a slug keeps the
            // file's table GUID; any later carrier of that slug in the same file has no GUID of its own (W24e).
            var firstInFile = new Dictionary<string, PefJoinEntity>(StringComparer.Ordinal);
            foreach (var entity in entities)
            {
                var slug = entity.SlugAsWritten;
                if (slug == null)
                {
                    continue;
                }

                if (!ReferenceEquals(bySlug[slug][0], entity))
                {
                    entity.LostSlug = true;
                }

                var key = FileKey(entity.FileIndex, slug);
                if (!firstInFile.ContainsKey(key))
                {
                    firstInFile[key] = entity;
                }
            }

            var reportedSlugs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entity in entities)
            {
                if (!entity.LostSlug || !reportedSlugs.Add(entity.SlugAsWritten))
                {
                    continue;
                }

                var carriersOfSlug = bySlug[entity.SlugAsWritten];
                AddDiagnostic(
                    PefDiagnosticKind.DuplicateSlug,
                    entity.FileName,
                    entity.Path,
                    "The slug '" + entity.SlugAsWritten + "' is used by " + carriersOfSlug.Count + " entities of the process; the first in reading "
                    + "order keeps it, the others are kept without a slug, under their GUIDs.",
                    entity.Line,
                    entity.Column,
                    carriersOfSlug.Select(carrier => new PefLocation(carrier.FileName, carrier.Path)));
            }

            // Table entries.
            var tables = new List<TableOccurrence>();
            for (var fileIndex = 0; fileIndex < files.Count; fileIndex++)
            {
                foreach (var entry in files[fileIndex].Table)
                {
                    tables.Add(new TableOccurrence(fileIndex, files[fileIndex], entry));
                }
            }

            var tablesByGuid = new Dictionary<Guid, List<TableOccurrence>>();
            foreach (var table in tables)
            {
                Bucket(tablesByGuid, table.Entry.Guid).Add(table);
            }

            var reportedTables = new HashSet<Guid>();
            foreach (var table in tables)
            {
                var same = tablesByGuid[table.Entry.Guid];
                if (same.Count > 1 && !ReferenceEquals(same[0], table) && reportedTables.Add(table.Entry.Guid))
                {
                    AddDiagnostic(
                        PefDiagnosticKind.GuidInTableTwice,
                        table.File.FileName,
                        table.Entry.Path,
                        "The GUID " + table.Entry.Guid.ToString("D") + " is in " + same.Count + " ids entries of the process; the first in reading order keeps it.",
                        table.Entry.Line,
                        table.Entry.Column,
                        same.Select(occurrence => new PefLocation(occurrence.File.FileName, occurrence.Entry.Path)));
                }
            }

            // Entities. Each entity's GUID before any regeneration (OwnGuid).
            var holders = new Dictionary<Guid, List<PefJoinEntity>>();
            foreach (var entity in entities)
            {
                if (entity.LostSlug)
                {
                    if (entity.Raw.WrittenId.HasValue)
                    {
                        entity.OwnGuid = entity.Raw.WrittenId;
                    }
                    else
                    {
                        // Only the first carrier in its file keeps the file's table GUID; a later one in that file has none (W24e).
                        var first = firstInFile[FileKey(entity.FileIndex, entity.SlugAsWritten)];
                        entity.OwnGuid = ReferenceEquals(first, entity) ? entity.Raw.Guid : (Guid?)null;
                    }
                }
                else
                {
                    entity.OwnGuid = entity.Raw.Guid;
                }

                if (entity.OwnGuid.HasValue)
                {
                    Bucket(holders, entity.OwnGuid.Value).Add(entity);
                }
                else
                {
                    entity.NeedsNewGuid = true;
                }
            }

            var reportedIds = new HashSet<Guid>();
            foreach (var entity in entities)
            {
                if (!entity.OwnGuid.HasValue)
                {
                    continue;
                }

                var guid = entity.OwnGuid.Value;
                var same = holders[guid];
                if (ReferenceEquals(same[0], entity))
                {
                    continue;
                }

                entity.NeedsNewGuid = true;
                if (!reportedIds.Add(guid))
                {
                    continue;
                }

                var related = new List<Located>();
                foreach (var holder in same)
                {
                    related.Add(new Located(holder.FileIndex, holder.Line, holder.Column, new PefLocation(holder.FileName, holder.Path)));
                }

                if (tablesByGuid.TryGetValue(guid, out var tableEntries))
                {
                    foreach (var table in tableEntries)
                    {
                        related.Add(new Located(table.FileIndex, table.Entry.Line, table.Entry.Column, new PefLocation(table.File.FileName, table.Entry.Path)));
                    }
                }

                AddDiagnostic(
                    PefDiagnosticKind.DuplicateId,
                    entity.FileName,
                    entity.Path,
                    "The GUID " + guid.ToString("D") + " is used by " + same.Count + " entities or ids entries of the process; the first in reading "
                    + "order keeps it, the later ones get new GUIDs.",
                    entity.Line,
                    entity.Column,
                    Sorted(related));
            }

            // Regeneration (W16). A GUID already in use, or a GUID the process repeated, is never handed out again.
            var used = new HashSet<Guid>();
            foreach (var table in tables)
            {
                used.Add(table.Entry.Guid);
            }

            foreach (var guid in holders.Keys)
            {
                used.Add(guid);
            }

            foreach (var entity in entities)
            {
                if (!entity.NeedsNewGuid)
                {
                    entity.FinalGuid = entity.OwnGuid.Value;
                    continue;
                }

                var original = (entity.OwnGuid ?? entity.Raw.Guid ?? Guid.Empty).ToString("D");
                var guid = PefDeterministicGuid.CreateUnique(original, entity.FileName, entity.Path, entity.FileOccurrence, used);
                used.Add(guid);
                entity.FinalGuid = guid;
                messages.Add(new PefMessage("GuidRegenerated", RegenerationText(entity, original, guid), entity.FileName, entity.Path));
            }

            BuildCarrierIndex();
        }

        private static string RegenerationText(PefJoinEntity entity, string original, Guid guid)
        {
            if (entity.LostSlug && !entity.OwnGuid.HasValue)
            {
                return "The slug '" + entity.SlugAsWritten + "' of this " + KindWord(entity.Kind) + " is repeated in its file; the entity is kept "
                    + "without a slug and gets the new GUID " + guid.ToString("D") + ".";
            }

            return "The GUID " + original + " of this " + KindWord(entity.Kind) + " is used by another entity; it gets the new GUID "
                + guid.ToString("D") + ".";
        }

        /// <summary>
        /// The index of carriers by key: each slug as written, and each GUID as read (lower case). An entity that lost its slug and kept
        /// a WrittenId (W16) is also a carrier of that GUID. Built once, in reading order, so lookups do not sort.
        /// </summary>
        private void BuildCarrierIndex()
        {
            foreach (var entity in entities)
            {
                if (entity.SlugAsWritten != null)
                {
                    Bucket(carriers, entity.SlugAsWritten).Add(entity);
                }

                if (entity.Raw.Guid.HasValue)
                {
                    Bucket(carriers, entity.Raw.Guid.Value.ToString("D")).Add(entity);
                }

                if (entity.LostSlug
                    && entity.Raw.WrittenId.HasValue
                    && entity.OwnGuid == entity.Raw.WrittenId
                    && entity.Raw.WrittenId != entity.Raw.Guid)
                {
                    Bucket(carriers, entity.Raw.WrittenId.Value.ToString("D")).Add(entity);
                }
            }
        }

        /// <summary>
        /// The process (spec section 9.3): the root's <c>process</c> block, or the part's process that the root includes. Every other
        /// process is dropped.
        /// </summary>
        private void ResolveProcess()
        {
            var rootProcess = root.Process == null ? null : byRaw[root.Process];
            var partProcesses = entities.Where(entity => entity.Kind == PefEntityKind.Process && entity.IsDefinition).ToList();

            if (rootProcess != null)
            {
                keptProcess = rootProcess;
                foreach (var process in partProcesses)
                {
                    Drop(process, PefDiagnosticKind.SecondProcess, "The root defines the process; this process in a part is a second process and is dropped.");
                }

                return;
            }

            var key = root.ProcessInclude;
            if (key != null)
            {
                var candidates = Lookup(key).Where(entity => entity.Kind == PefEntityKind.Process && entity.IsDefinition).ToList();
                if (candidates.Count > 0)
                {
                    keptProcess = candidates[0];
                    foreach (var process in partProcesses)
                    {
                        if (!ReferenceEquals(process, keptProcess))
                        {
                            Drop(process, PefDiagnosticKind.NotADefinition, "The root does not include this part's process; it is dropped.");
                        }
                    }
                }
                else
                {
                    var names = Lookup(key);
                    AddLossyDiagnostic(
                        names.Count > 0 ? PefDiagnosticKind.NotADefinition : PefDiagnosticKind.Dangling,
                        rootName,
                        "process",
                        names.Count > 0
                            ? "The process include '@" + key + "' names " + Describe(names[0]) + ", which is not a process of a part; the include is removed."
                            : "The process include '@" + key + "' names no entity of the process; the include is removed.",
                        null,
                        null);
                    foreach (var process in partProcesses)
                    {
                        Drop(process, PefDiagnosticKind.NotADefinition, "The root does not include this part's process; it is dropped.");
                    }
                }
            }
            else
            {
                foreach (var process in partProcesses)
                {
                    Drop(process, PefDiagnosticKind.NotADefinition, "The root does not include this part's process; it is dropped.");
                }
            }

            if (keptProcess == null)
            {
                AddDiagnostic(PefDiagnosticKind.NoProcess, rootName, "process", "The root has no readable process.", null, null);
            }
        }

        private void Drop(PefJoinEntity entity, PefDiagnosticKind kind, string message)
        {
            entity.Dropped = true;
            AddLossyDiagnostic(kind, entity.FileName, entity.Path, message, entity.Line, entity.Column);
        }

        /// <summary>
        /// Collects every include in the in-place subtree of the kept process and of each top-level definition that is not dropped.
        /// Each owner is walked with an explicit stack; the includes are then put in reading order.
        /// </summary>
        private void CollectSites()
        {
            var owners = new List<PefJoinEntity>();
            if (keptProcess != null)
            {
                owners.Add(keptProcess);
            }

            foreach (var entity in entities)
            {
                if (entity.IsDefinition && entity.Kind != PefEntityKind.Process && !entity.Dropped)
                {
                    owners.Add(entity);
                }
            }

            var found = new List<PefJoinSite>();
            foreach (var owner in owners)
            {
                var pending = new Stack<PefRawEntity>();
                pending.Push(owner.Raw);
                while (pending.Count > 0)
                {
                    var raw = pending.Pop();
                    foreach (var list in ChildListsOf(raw))
                    {
                        foreach (var child in list.Value)
                        {
                            if (child.IsInclude)
                            {
                                found.Add(new PefJoinSite(owner, list.Key, child));
                            }
                            else
                            {
                                pending.Push(child.Entity);
                            }
                        }
                    }
                }
            }

            sites = found
                .OrderBy(site => site.Owner.FileIndex)
                .ThenBy(site => site.Child.Line)
                .ThenBy(site => site.Child.Column)
                .ToList();
        }

        /// <summary>
        /// Resolves every include to a top-level definition of the list's kind (spec section 8.2). Dangling and NotADefinition remove
        /// the include.
        /// </summary>
        private void ResolveSites()
        {
            foreach (var site in sites)
            {
                var key = site.Child.IncludeKey;
                var found = Lookup(key);
                PefJoinEntity target = null;
                foreach (var candidate in found)
                {
                    if (candidate.IsDefinition && candidate.Kind == site.ChildKind && !candidate.Dropped)
                    {
                        target = candidate;
                        break;
                    }
                }

                if (target != null)
                {
                    site.Target = target;
                    continue;
                }

                site.Removed = true;
                if (found.Count > 0)
                {
                    AddLossyDiagnostic(
                        PefDiagnosticKind.NotADefinition,
                        site.Owner.FileName,
                        site.Child.Path,
                        "The include '@" + key + "' names " + Describe(found[0]) + ", which is not a top-level definition of kind "
                        + KindWord(site.ChildKind) + "; the include is removed.",
                        site.Child.Line,
                        site.Child.Column);
                }
                else
                {
                    AddLossyDiagnostic(
                        PefDiagnosticKind.Dangling,
                        site.Owner.FileName,
                        site.Child.Path,
                        "The include '@" + key + "' names no entity of the process; the include is removed.",
                        site.Child.Line,
                        site.Child.Column);
                }
            }
        }

        /// <summary>
        /// A definition included more than once: the first include in reading order is kept, the others are removed (W24d). One error
        /// for the definition, listing every include (spec section 8.2). Runs before the cycle check, so a second include that would
        /// close a ring is removed and no ring is found through it.
        /// </summary>
        private void CheckIncludedTwice()
        {
            var byTarget = new Dictionary<PefJoinEntity, List<PefJoinSite>>();
            foreach (var site in sites)
            {
                if (IsLive(site))
                {
                    Bucket(byTarget, site.Target).Add(site);
                }
            }

            var reported = new HashSet<PefJoinEntity>();
            foreach (var site in sites)
            {
                if (!IsLive(site))
                {
                    continue;
                }

                var same = byTarget[site.Target];
                if (same.Count < 2)
                {
                    continue;
                }

                if (!ReferenceEquals(same[0], site))
                {
                    site.Removed = true;
                    lossy.Add(site.Owner.FileName);
                }

                if (reported.Add(site.Target))
                {
                    var target = site.Target;
                    AddDiagnostic(
                        PefDiagnosticKind.IncludedTwice,
                        target.FileName,
                        target.Path,
                        "The " + KindWord(target.Kind) + " " + Name(target) + " is included " + same.Count
                        + " times; the first include is kept, the others are removed.",
                        target.Line,
                        target.Column,
                        same.Select(include => new PefLocation(include.Owner.FileName, include.Child.Path)));
                }
            }
        }

        /// <summary>
        /// Drops every definition on a cycle of the remaining includes (spec section 8.2). Each cycle is one error that names its members.
        /// A cycle can only form from includes that were kept by <see cref="CheckIncludedTwice"/>, so every include into a dropped member
        /// comes from a dropped owner and nothing else needs a recovery.
        /// </summary>
        private void DropCycles()
        {
            var nodes = entities.Where(entity => entity.IsDefinition && entity.Kind != PefEntityKind.Process && !entity.Dropped).ToList();
            var edges = new Dictionary<PefJoinEntity, List<PefJoinEntity>>();
            foreach (var site in sites)
            {
                if (IsLive(site) && site.Owner.Kind != PefEntityKind.Process)
                {
                    Bucket(edges, site.Owner).Add(site.Target);
                }
            }

            foreach (var component in CyclicComponents(nodes, edges))
            {
                foreach (var member in component)
                {
                    member.Dropped = true;
                    lossy.Add(member.FileName);
                }

                var first = component[0];
                AddDiagnostic(
                    PefDiagnosticKind.Cycle,
                    first.FileName,
                    first.Path,
                    "The definitions " + string.Join(", ", component.Select(Describe).ToArray())
                    + " include each other; every one of them is dropped.",
                    first.Line,
                    first.Column,
                    component.Select(member => new PefLocation(member.FileName, member.Path)));
            }
        }

        /// <summary>
        /// Keeps the live placements and warns about every definition nothing includes (spec section 8.4).
        /// </summary>
        private void FindPlacements()
        {
            foreach (var site in sites)
            {
                if (IsLive(site) && !site.Owner.Dropped && !site.Target.Dropped)
                {
                    placementByChild[site.Child] = site;
                    placed.Add(site.Target);
                }
            }

            foreach (var entity in entities)
            {
                if (IsUnplaced(entity))
                {
                    AddDiagnostic(
                        PefDiagnosticKind.Unreferenced,
                        entity.FileName,
                        entity.Path,
                        "The " + KindWord(entity.Kind) + " " + Name(entity) + " is not included anywhere; it is kept unplaced.",
                        entity.Line,
                        entity.Column);
                }
            }
        }

        private bool IsLive(PefJoinSite site)
        {
            return !site.Removed && site.Target != null;
        }

        private void AddFileDiagnostics(PefRawFile file)
        {
            diagnostics.AddRange(file.Diagnostics);
            if (file.Lossy)
            {
                lossy.Add(file.FileName);
            }
        }

        private void AddDiagnostic(
            PefDiagnosticKind kind,
            string fileName,
            string path,
            string message,
            int? line,
            int? column,
            IEnumerable<PefLocation> related = null)
        {
            diagnostics.Add(new PefDiagnostic(kind, fileName, path, message, line, column, related));
        }

        private void AddLossyDiagnostic(
            PefDiagnosticKind kind,
            string fileName,
            string path,
            string message,
            int? line,
            int? column)
        {
            AddDiagnostic(kind, fileName, path, message, line, column);
            lossy.Add(fileName);
        }

        private static IReadOnlyList<PefJoinEntity> LookupIn(Dictionary<string, List<PefJoinEntity>> index, string key)
        {
            if (key == null)
            {
                return NoEntities;
            }

            if (PefKeyGrammar.TryParseGuid(key, out var guid))
            {
                key = guid.ToString("D");
            }

            if (index.TryGetValue(key, out var found))
            {
                return found;
            }

            return NoEntities;
        }

        private static IEnumerable<KeyValuePair<PefEntityKind, List<PefRawChild>>> ChildListsOf(PefRawEntity raw)
        {
            switch (raw.Kind)
            {
                case PefEntityKind.Process:
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Chapter, raw.Chapters);
                    break;
                case PefEntityKind.Chapter:
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Step, raw.Steps);
                    break;
                case PefEntityKind.Step:
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Behavior, raw.Behaviors);
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Transition, raw.Transitions);
                    break;
                case PefEntityKind.Transition:
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Condition, raw.Conditions);
                    break;
                case PefEntityKind.Behavior:
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Behavior, raw.Behaviors);
                    yield return new KeyValuePair<PefEntityKind, List<PefRawChild>>(PefEntityKind.Chapter, raw.Chapters);
                    break;
            }
        }

        /// <summary>
        /// The strongly connected components that contain a cycle (more than one member, or a definition that includes itself), found
        /// with an explicit stack (Tarjan). Each component is in reading order; the components are in reading order of their first member.
        /// </summary>
        private static List<List<PefJoinEntity>> CyclicComponents(
            IReadOnlyList<PefJoinEntity> nodes,
            Dictionary<PefJoinEntity, List<PefJoinEntity>> edges)
        {
            var index = new Dictionary<PefJoinEntity, int>();
            var low = new Dictionary<PefJoinEntity, int>();
            var onStack = new HashSet<PefJoinEntity>();
            var stack = new Stack<PefJoinEntity>();
            var result = new List<List<PefJoinEntity>>();
            var counter = 0;

            foreach (var start in nodes)
            {
                if (index.ContainsKey(start))
                {
                    continue;
                }

                var work = new Stack<KeyValuePair<PefJoinEntity, int>>();
                index[start] = counter;
                low[start] = counter;
                counter++;
                stack.Push(start);
                onStack.Add(start);
                work.Push(new KeyValuePair<PefJoinEntity, int>(start, 0));

                while (work.Count > 0)
                {
                    var frame = work.Pop();
                    var node = frame.Key;
                    var next = frame.Value;
                    var outgoing = edges.TryGetValue(node, out var list) ? list : new List<PefJoinEntity>();

                    if (next < outgoing.Count)
                    {
                        work.Push(new KeyValuePair<PefJoinEntity, int>(node, next + 1));
                        var target = outgoing[next];
                        if (!index.ContainsKey(target))
                        {
                            index[target] = counter;
                            low[target] = counter;
                            counter++;
                            stack.Push(target);
                            onStack.Add(target);
                            work.Push(new KeyValuePair<PefJoinEntity, int>(target, 0));
                        }
                        else if (onStack.Contains(target))
                        {
                            low[node] = Math.Min(low[node], index[target]);
                        }

                        continue;
                    }

                    if (low[node] == index[node])
                    {
                        var component = new List<PefJoinEntity>();
                        PefJoinEntity member;
                        do
                        {
                            member = stack.Pop();
                            onStack.Remove(member);
                            component.Add(member);
                        }
                        while (!ReferenceEquals(member, node));

                        var selfLoop = outgoing.Contains(node);
                        if (component.Count > 1 || selfLoop)
                        {
                            component.Sort((left, right) => left.Order.CompareTo(right.Order));
                            result.Add(component);
                        }
                    }

                    if (work.Count > 0)
                    {
                        var parent = work.Peek().Key;
                        low[parent] = Math.Min(low[parent], low[node]);
                    }
                }
            }

            result.Sort((left, right) => left[0].Order.CompareTo(right[0].Order));
            return result;
        }

        private static List<PefLocation> Sorted(List<Located> items)
        {
            return items
                .OrderBy(item => item.FileIndex)
                .ThenBy(item => item.Line)
                .ThenBy(item => item.Column)
                .Select(item => item.Location)
                .ToList();
        }

        private static string FileKey(int fileIndex, string text)
        {
            return fileIndex.ToString(CultureInfo.InvariantCulture) + "|" + text;
        }

        private static List<PefJoinEntity> Bucket(Dictionary<string, List<PefJoinEntity>> map, string key)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<PefJoinEntity>();
                map[key] = list;
            }

            return list;
        }

        private static List<PefJoinEntity> Bucket(Dictionary<Guid, List<PefJoinEntity>> map, Guid key)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<PefJoinEntity>();
                map[key] = list;
            }

            return list;
        }

        private static List<PefJoinEntity> Bucket(Dictionary<PefJoinEntity, List<PefJoinEntity>> map, PefJoinEntity key)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<PefJoinEntity>();
                map[key] = list;
            }

            return list;
        }

        private static List<PefJoinSite> Bucket(Dictionary<PefJoinEntity, List<PefJoinSite>> map, PefJoinEntity key)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<PefJoinSite>();
                map[key] = list;
            }

            return list;
        }

        private static List<TableOccurrence> Bucket(Dictionary<Guid, List<TableOccurrence>> map, Guid key)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<TableOccurrence>();
                map[key] = list;
            }

            return list;
        }

        private static string KindWord(PefEntityKind kind)
        {
            switch (kind)
            {
                case PefEntityKind.Process:
                    return "process";
                case PefEntityKind.Chapter:
                    return "chapter";
                case PefEntityKind.Step:
                    return "step";
                case PefEntityKind.Transition:
                    return "transition";
                case PefEntityKind.Behavior:
                    return "behavior";
                default:
                    return "condition";
            }
        }

        private static string Name(PefJoinEntity entity)
        {
            return entity.SlugAsWritten ?? entity.Raw.Guid?.ToString("D") ?? "(no key)";
        }

        private static string Describe(PefJoinEntity entity)
        {
            return KindWord(entity.Kind) + " " + Name(entity) + " in " + entity.FileName + " at " + entity.Path;
        }

        private sealed class TableOccurrence
        {
            public TableOccurrence(int fileIndex, PefRawFile file, PefRawTableEntry entry)
            {
                FileIndex = fileIndex;
                File = file;
                Entry = entry;
            }

            public int FileIndex { get; }

            public PefRawFile File { get; }

            public PefRawTableEntry Entry { get; }
        }

        private sealed class Located
        {
            public Located(int fileIndex, int line, int column, PefLocation location)
            {
                FileIndex = fileIndex;
                Line = line;
                Column = column;
                Location = location;
            }

            public int FileIndex { get; }

            public int Line { get; }

            public int Column { get; }

            public PefLocation Location { get; }
        }
    }
}
