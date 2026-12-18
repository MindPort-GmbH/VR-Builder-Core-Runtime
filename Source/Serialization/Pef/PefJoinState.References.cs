using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The reference step of the join (spec sections 6.1, 6.2, 14.1 step 5 and 15; requirements W16, W18, W25, R8 and R12). Runs after
    /// the placements are known and before the document is built. It marks the entities in the model, resolves every link
    /// (<c>startChapter</c>, <c>startStep</c>, <c>to</c>) and every entity reference in the parameters of behaviours and conditions
    /// to the final GUIDs, and leaves out what cannot be resolved. Iterative throughout: no recursion over entities, links or
    /// parameters. Each key's candidates are collected once (per distinct key), and the own-scope tests use model pre/post numbers and a
    /// range-minimum table, so a reference costs O(log m) for m carriers of its key, not O(m).
    /// </summary>
    internal sealed partial class PefJoinState
    {
        private static readonly List<PefJoinEntity> NoCandidates = new List<PefJoinEntity>();

        private readonly Dictionary<string, KeyCandidates> candidateCache = new Dictionary<string, KeyCandidates>(StringComparer.Ordinal);

        /// <summary>
        /// Marks the model, then resolves the links and the parameters of every entity of the model, in reading order.
        /// </summary>
        private void ResolveReferences()
        {
            MarkModel();

            foreach (var entity in entities)
            {
                if (!entity.InModel)
                {
                    continue;
                }

                switch (entity.Kind)
                {
                    case PefEntityKind.Process:
                        ResolveLinkOf(entity, entity.Raw.StartLink, PefEntityKind.Chapter, entity, "startChapter");
                        break;
                    case PefEntityKind.Chapter:
                        ResolveLinkOf(entity, entity.Raw.StartLink, PefEntityKind.Step, entity, "startStep");
                        break;
                    case PefEntityKind.Transition:
                        ResolveTransitionLink(entity);
                        break;
                    case PefEntityKind.Behavior:
                    case PefEntityKind.Condition:
                        entity.ResolvedParams = ResolveParams(entity);
                        break;
                }
            }
        }

        /// <summary>
        /// Walks the kept process and the unplaced definitions, following in-place children and placements, and marks every entity they
        /// reach as in the model with its model parent and its pre and post numbers (the subtree of an entity is the range from its pre
        /// number to its post number). Each entity is entered once; the walk uses an explicit stack.
        /// </summary>
        private void MarkModel()
        {
            var clock = 0;
            var roots = new List<PefJoinEntity>();
            if (keptProcess != null)
            {
                roots.Add(keptProcess);
            }

            foreach (var entity in entities)
            {
                if (IsUnplaced(entity))
                {
                    roots.Add(entity);
                }
            }

            var frames = new Stack<ModelFrame>();
            foreach (var root in roots)
            {
                if (root.InModel)
                {
                    continue;
                }

                Enter(root, null, clock++);
                frames.Push(new ModelFrame(root, ChildrenOf(root)));
                while (frames.Count > 0)
                {
                    var frame = frames.Peek();
                    if (frame.Next < frame.Children.Count)
                    {
                        var child = frame.Children[frame.Next++];
                        if (child.InModel)
                        {
                            continue;
                        }

                        Enter(child, frame.Entity, clock++);
                        frames.Push(new ModelFrame(child, ChildrenOf(child)));
                    }
                    else
                    {
                        frame.Entity.ModelPost = clock - 1;
                        frames.Pop();
                    }
                }
            }
        }

        private static void Enter(PefJoinEntity entity, PefJoinEntity parent, int pre)
        {
            entity.InModel = true;
            entity.Parent = parent;
            entity.ModelPre = pre;
        }

        /// <summary>
        /// The children of an entity in the model: its in-place children and the definitions its includes place, in list order.
        /// </summary>
        private List<PefJoinEntity> ChildrenOf(PefJoinEntity owner)
        {
            var children = new List<PefJoinEntity>();
            foreach (var list in ChildListsOf(owner.Raw))
            {
                foreach (var child in list.Value)
                {
                    if (child.Entity != null)
                    {
                        children.Add(EntityOf(child.Entity));
                    }
                    else if (TryGetPlacement(child, out var site))
                    {
                        children.Add(site.Target);
                    }
                }
            }

            return children;
        }

        /// <summary>
        /// The link of a transition. Its own chapter is the chapter of its step. A transition whose step has no chapter at all, or that
        /// has no step, follows B2: the target need only exist and be a step (requirement B2, W25c).
        /// </summary>
        private void ResolveTransitionLink(PefJoinEntity transition)
        {
            var step = transition.Parent;
            PefJoinEntity chapter = null;
            if (step != null)
            {
                chapter = step.Parent;
            }

            // Without a chapter there is no scope; the chapter is the allowed parent only when there is one.
            ResolveLinkOf(transition, transition.Raw.To, PefEntityKind.Step, chapter, "to");
        }

        /// <summary>
        /// Resolves one link of <paramref name="source"/> and stores the final GUID on it. A link that names nothing, or names only
        /// entities that are not in the model, is Dangling; one whose live carriers are of another kind, or are not inside
        /// <paramref name="allowedParent"/>, is WrongTarget. Either leaves the link out and makes the file lossy (spec section 14.3).
        /// </summary>
        /// <param name="source">The entity that holds the link.</param>
        /// <param name="key">The link as the file wrote it. Null when the entity has no such link.</param>
        /// <param name="kind">The kind the link names.</param>
        /// <param name="allowedParent">The entity the target must be a child of, or null when the link has no scope.</param>
        /// <param name="linkName">The key the link is written under, for the path.</param>
        private void ResolveLinkOf(PefJoinEntity source, string key, PefEntityKind kind, PefJoinEntity allowedParent, string linkName)
        {
            if (key == null)
            {
                return;
            }

            var path = PefPath.Key(source.Path, linkName);
            var candidates = CandidatesOf(key);
            if (!candidates.HasCarriers)
            {
                LinkLeftOut(PefDiagnosticKind.Dangling, source, path, "The " + linkName + " '" + key + "' names no entity of the process; the link is left out.");
                return;
            }

            if (candidates.Live.Count == 0)
            {
                LinkLeftOut(
                    PefDiagnosticKind.Dangling,
                    source,
                    path,
                    "The " + linkName + " '" + key + "' names an entity that is not in the process (it was dropped); the link is left out.");
                return;
            }

            var ofKind = candidates.OfKind(kind);
            if (ofKind.Count == 0)
            {
                LinkLeftOut(
                    PefDiagnosticKind.WrongTarget,
                    source,
                    path,
                    "The " + linkName + " '" + key + "' names a " + KindWord(candidates.Live[0].Kind) + ", not a " + KindWord(kind) + "; the link is left out.");
                return;
            }

            var pool = ofKind;
            if (allowedParent != null)
            {
                pool = candidates.OfKindUnder(kind, allowedParent);
                if (pool.Count == 0)
                {
                    LinkLeftOut(
                        PefDiagnosticKind.WrongTarget,
                        source,
                        path,
                        "The " + linkName + " '" + key + "' names a " + KindWord(kind) + " outside " + Describe(allowedParent)
                        + "; the link is left out.");
                    return;
                }
            }

            if (pool.Count > 1)
            {
                AddAmbiguous(source, path, key, pool.Count);
            }

            source.ResolvedLink = pool[0].FinalGuid;
        }

        private void LinkLeftOut(PefDiagnosticKind kind, PefJoinEntity source, string path, string message)
        {
            AddLossyDiagnostic(kind, source.FileName, path, message, source.Line, source.Column);
        }

        private void AddAmbiguous(PefJoinEntity source, string path, string key, int count)
        {
            messages.Add(new PefMessage(
                "AmbiguousReference",
                "The key '" + key + "' names " + count + " entities that fit here; the first in reading order is taken.",
                source.FileName,
                path));
        }

        /// <summary>
        /// The candidates of a key, collected once per distinct key: the live carriers in reading order, their kinds, and their parents.
        /// </summary>
        private KeyCandidates CandidatesOf(string key)
        {
            var normalized = PefKeyGrammar.TryParseGuid(key, out var guid) ? guid.ToString("D") : key;
            if (candidateCache.TryGetValue(normalized, out var cached))
            {
                return cached;
            }

            var created = new KeyCandidates();
            var carriers = Lookup(normalized);
            created.HasCarriers = carriers.Count > 0;
            foreach (var carrier in carriers)
            {
                if (carrier.InModel)
                {
                    created.Add(carrier);
                }
            }

            candidateCache[normalized] = created;
            return created;
        }

        /// <summary>
        /// Resolves the entity references of a holder's parameters (spec section 6.2, requirement W25). Every string value that starts with
        /// a single <c>@</c> must name a live entity of any kind; a reference that does not is Dangling and its nearest enclosing list
        /// entry is removed, or else the top-level parameter (requirement R12). A value that starts with <c>@@</c> is unescaped when the
        /// copy is made. Map keys are never read as references. Returns a new mapping; the raw parameters stay as the file wrote them.
        /// </summary>
        private PefNode ResolveParams(PefJoinEntity holder)
        {
            var root = holder.Raw.Params;
            var removed = new HashSet<PefNode>();
            var resolved = new Dictionary<PefNode, Guid>();

            // Pass one: find the references and the entries that go. Each frame knows its path and the entry that holds it.
            var pending = new Stack<ParamFrame>();
            pending.Push(new ParamFrame(root, PefPath.Key(holder.Path, "params"), null, null, false, true));
            while (pending.Count > 0)
            {
                var frame = pending.Pop();
                var node = frame.Node;
                switch (node.Kind)
                {
                    case PefNodeKind.Mapping:
                        for (var i = 0; i < node.Count; i++)
                        {
                            var child = node.ValueAt(i);
                            var childPath = PefPath.Key(frame.Path, node.Keys[i]);
                            pending.Push(frame.IsRoot
                                ? new ParamFrame(child, childPath, child, childPath, true, false)
                                : new ParamFrame(child, childPath, frame.Entry, frame.EntryPath, frame.EntryIsTopLevel, false));
                        }

                        break;
                    case PefNodeKind.Sequence:
                        var items = node.Items;
                        for (var i = 0; i < items.Count; i++)
                        {
                            var itemPath = PefPath.Index(frame.Path, i);
                            pending.Push(new ParamFrame(items[i], itemPath, items[i], itemPath, false, false));
                        }

                        break;
                    case PefNodeKind.Text:
                        CheckReference(holder, frame, removed, resolved);
                        break;
                }
            }

            // Pass two: copy the tree, leaving out the removed entries, resolving references and unescaping "@@". Explicit stack.
            var copy = CopyShallow(root, resolved);
            var copies = new Stack<CopyPair>();
            copies.Push(new CopyPair(root, copy));
            while (copies.Count > 0)
            {
                var pair = copies.Pop();
                if (pair.Source.Kind == PefNodeKind.Mapping)
                {
                    var source = pair.Source;
                    for (var i = 0; i < source.Count; i++)
                    {
                        var child = source.ValueAt(i);
                        if (removed.Contains(child))
                        {
                            continue;
                        }

                        var childCopy = CopyShallow(child, resolved);
                        pair.Target.Add(source.Keys[i], childCopy);
                        if (child.Kind == PefNodeKind.Mapping || child.Kind == PefNodeKind.Sequence)
                        {
                            copies.Push(new CopyPair(child, childCopy));
                        }
                    }
                }
                else if (pair.Source.Kind == PefNodeKind.Sequence)
                {
                    foreach (var child in pair.Source.Items)
                    {
                        if (removed.Contains(child))
                        {
                            continue;
                        }

                        var childCopy = CopyShallow(child, resolved);
                        pair.Target.Add(childCopy);
                        if (child.Kind == PefNodeKind.Mapping || child.Kind == PefNodeKind.Sequence)
                        {
                            copies.Push(new CopyPair(child, childCopy));
                        }
                    }
                }
            }

            return copy;
        }

        private void CheckReference(PefJoinEntity holder, ParamFrame frame, HashSet<PefNode> removed, Dictionary<PefNode, Guid> resolved)
        {
            var text = frame.Node.AsText;
            if (text.Length == 0 || text[0] != '@' || (text.Length > 1 && text[1] == '@'))
            {
                return;
            }

            var key = text.Substring(1);
            if (!PefKeyGrammar.IsSlug(key) && !PefKeyGrammar.IsGuidShape(key))
            {
                RemoveEntry(holder, frame, removed,
                    "The reference '" + text + "' is not '@' followed by a key; " + DescribeRemoval(frame) + " is removed.");
                return;
            }

            var candidates = CandidatesOf(key);
            if (candidates.Live.Count == 0)
            {
                RemoveEntry(holder, frame, removed,
                    "The reference '" + text + "' names no entity of the process; " + DescribeRemoval(frame) + " is removed.");
                return;
            }

            // W18: the holder's own behaviour and its subtree first, then reading order. The live list is in reading order, so the
            // smallest index in a range is the first in reading order.
            var chosen = candidates.Live[0];
            var pool = candidates.Live.Count;
            if (candidates.Live.Count > 1 && candidates.TryInside(holder, out var insideIndex, out var insideCount))
            {
                chosen = candidates.Live[insideIndex];
                pool = insideCount;
            }

            if (pool > 1)
            {
                AddAmbiguous(holder, frame.Path, key, pool);
            }

            resolved[frame.Node] = chosen.FinalGuid;
        }

        private void RemoveEntry(PefJoinEntity holder, ParamFrame frame, HashSet<PefNode> removed, string message)
        {
            removed.Add(frame.Entry);
            AddLossyDiagnostic(PefDiagnosticKind.Dangling, holder.FileName, frame.Path, message, frame.Node.Line, frame.Node.Column);
        }

        private static string DescribeRemoval(ParamFrame frame)
        {
            return frame.EntryIsTopLevel
                ? "the parameter at " + frame.EntryPath
                : "the list entry at " + frame.EntryPath;
        }

        /// <summary>
        /// A shallow copy of a node: containers are empty, a text is resolved (a reference) or unescaped (<c>@@</c>).
        /// </summary>
        private static PefNode CopyShallow(PefNode node, Dictionary<PefNode, Guid> resolved)
        {
            PefNode copy;
            switch (node.Kind)
            {
                case PefNodeKind.Mapping:
                    copy = PefNode.Mapping();
                    break;
                case PefNodeKind.Sequence:
                    copy = PefNode.Sequence(node.Flow);
                    break;
                case PefNodeKind.Text:
                    copy = PefNode.Text(TextOf(node, resolved));
                    break;
                case PefNodeKind.Boolean:
                    copy = PefNode.Bool(node.AsBool);
                    break;
                case PefNodeKind.Integer:
                    copy = PefNode.Integer(node.AsInteger);
                    break;
                default:
                    copy = PefNode.Float(node.AsFloat);
                    break;
            }

            copy.Flow = node.Flow;
            copy.Line = node.Line;
            copy.Column = node.Column;
            return copy;
        }

        private static string TextOf(PefNode node, Dictionary<PefNode, Guid> resolved)
        {
            if (resolved.TryGetValue(node, out var guid))
            {
                return guid.ToString("D");
            }

            var text = node.AsText;
            return text.Length > 1 && text[0] == '@' && text[1] == '@' ? text.Substring(1) : text;
        }

        /// <summary>
        /// The live carriers of one key, in reading order, with the indexes that answer the scope questions: the carriers of a kind, the
        /// carriers of a kind under a parent, and (built on first use) the carriers by pre number with a range-minimum table over their
        /// reading-order positions.
        /// </summary>
        private sealed class KeyCandidates
        {
            private readonly Dictionary<PefEntityKind, List<PefJoinEntity>> byKind = new Dictionary<PefEntityKind, List<PefJoinEntity>>();
            private readonly Dictionary<PefEntityKind, Dictionary<PefJoinEntity, List<PefJoinEntity>>> byKindUnder =
                new Dictionary<PefEntityKind, Dictionary<PefJoinEntity, List<PefJoinEntity>>>();
            private int[] sortedPre;
            private int[][] rangeMinimum;

            public bool HasCarriers { get; set; }

            /// <summary>
            /// The live carriers in reading order.
            /// </summary>
            public List<PefJoinEntity> Live { get; } = new List<PefJoinEntity>();

            internal void Add(PefJoinEntity carrier)
            {
                Live.Add(carrier);
                if (!byKind.TryGetValue(carrier.Kind, out var kindList))
                {
                    kindList = new List<PefJoinEntity>();
                    byKind[carrier.Kind] = kindList;
                }

                kindList.Add(carrier);

                if (carrier.Parent != null)
                {
                    if (!byKindUnder.TryGetValue(carrier.Kind, out var under))
                    {
                        under = new Dictionary<PefJoinEntity, List<PefJoinEntity>>();
                        byKindUnder[carrier.Kind] = under;
                    }

                    if (!under.TryGetValue(carrier.Parent, out var parentList))
                    {
                        parentList = new List<PefJoinEntity>();
                        under[carrier.Parent] = parentList;
                    }

                    parentList.Add(carrier);
                }
            }

            /// <summary>
            /// The live carriers of a kind, in reading order.
            /// </summary>
            public List<PefJoinEntity> OfKind(PefEntityKind kind)
            {
                return byKind.TryGetValue(kind, out var list) ? list : NoCandidates;
            }

            /// <summary>
            /// The live carriers of a kind whose model parent is <paramref name="parent"/>, in reading order.
            /// </summary>
            public List<PefJoinEntity> OfKindUnder(PefEntityKind kind, PefJoinEntity parent)
            {
                if (byKindUnder.TryGetValue(kind, out var under) && under.TryGetValue(parent, out var list))
                {
                    return list;
                }

                return NoCandidates;
            }

            /// <summary>
            /// The live carriers inside the subtree of <paramref name="holder"/> (the holder itself included). Returns the reading-order
            /// index of the first of them and how many there are; false when none is inside.
            /// </summary>
            public bool TryInside(PefJoinEntity holder, out int firstIndex, out int count)
            {
                EnsureRangeIndex();
                var low = LowerBound(holder.ModelPre);
                var high = UpperBound(holder.ModelPost);
                count = high - low;
                if (count <= 0)
                {
                    firstIndex = -1;
                    return false;
                }

                firstIndex = RangeMinimum(low, high - 1);
                return true;
            }

            private void EnsureRangeIndex()
            {
                if (sortedPre != null)
                {
                    return;
                }

                var order = Enumerable.Range(0, Live.Count).OrderBy(index => Live[index].ModelPre).ToArray();
                sortedPre = new int[order.Length];
                var level = new int[order.Length];
                for (var i = 0; i < order.Length; i++)
                {
                    sortedPre[i] = Live[order[i]].ModelPre;
                    level[i] = order[i];
                }

                var levels = new List<int[]> { level };
                for (var span = 2; span <= order.Length; span *= 2)
                {
                    var previous = levels[levels.Count - 1];
                    var next = new int[order.Length - span + 1];
                    for (var i = 0; i < next.Length; i++)
                    {
                        next[i] = Math.Min(previous[i], previous[i + span / 2]);
                    }

                    levels.Add(next);
                }

                rangeMinimum = levels.ToArray();
            }

            private int LowerBound(int value)
            {
                var low = 0;
                var high = sortedPre.Length;
                while (low < high)
                {
                    var middle = (low + high) / 2;
                    if (sortedPre[middle] < value)
                    {
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle;
                    }
                }

                return low;
            }

            private int UpperBound(int value)
            {
                var low = 0;
                var high = sortedPre.Length;
                while (low < high)
                {
                    var middle = (low + high) / 2;
                    if (sortedPre[middle] <= value)
                    {
                        low = middle + 1;
                    }
                    else
                    {
                        high = middle;
                    }
                }

                return low;
            }

            /// <summary>
            /// The smallest reading-order index among the sorted positions from <paramref name="from"/> to <paramref name="to"/>, inclusive.
            /// </summary>
            private int RangeMinimum(int from, int to)
            {
                var length = to - from + 1;
                var level = 0;
                while ((1 << (level + 1)) <= length)
                {
                    level++;
                }

                return Math.Min(rangeMinimum[level][from], rangeMinimum[level][to - (1 << level) + 1]);
            }
        }

        /// <summary>
        /// One step of the iterative model walk: an entity whose children are not all visited yet.
        /// </summary>
        private sealed class ModelFrame
        {
            public ModelFrame(PefJoinEntity entity, List<PefJoinEntity> children)
            {
                Entity = entity;
                Children = children;
            }

            public PefJoinEntity Entity { get; }

            public List<PefJoinEntity> Children { get; }

            public int Next { get; set; }
        }

        /// <summary>
        /// A node to visit in pass one, with the path of the node and the entry it belongs to: the nearest enclosing list entry, or else the
        /// top-level parameter (requirement R12).
        /// </summary>
        private sealed class ParamFrame
        {
            public ParamFrame(PefNode node, string path, PefNode entry, string entryPath, bool entryIsTopLevel, bool isRoot)
            {
                Node = node;
                Path = path;
                Entry = entry;
                EntryPath = entryPath;
                EntryIsTopLevel = entryIsTopLevel;
                IsRoot = isRoot;
            }

            public PefNode Node { get; }

            public string Path { get; }

            public PefNode Entry { get; }

            public string EntryPath { get; }

            public bool EntryIsTopLevel { get; }

            public bool IsRoot { get; }
        }

        /// <summary>
        /// A container of the source tree and the copy that is being filled in pass two.
        /// </summary>
        private sealed class CopyPair
        {
            public CopyPair(PefNode source, PefNode target)
            {
                Source = source;
                Target = target;
            }

            public PefNode Source { get; }

            public PefNode Target { get; }
        }
    }
}
