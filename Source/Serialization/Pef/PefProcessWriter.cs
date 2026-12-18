using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Writes a loaded process as the texts of its root and its parts (spec sections 5.4, 5.5, 6.2, 7, 8, 9 and 13; requirements W14, W16,
    /// W25 and W27). The writer is strict: it refuses, with a named <see cref="PefWriteException"/> and no output, every model that a
    /// conforming reader would reject, and it does no I/O.
    ///
    /// The steps, all iterative (W11): index every entity with its tree parent and its file; assign keys (the stored slug, else the
    /// lower-case GUID); check links; lay out the parts; build one mapping per entity in the key order of section 7.2; wire the children
    /// (in place, or as an include); collect the definitions of each file in the order of section 13.4; serialise with
    /// <see cref="PefYamlWriter"/>.
    ///
    /// The model is not changed. Entities with no form record are written in place (W27d). Decisions beyond the spec text are listed in
    /// the task report and at each place they apply.
    /// </summary>
    internal static class PefProcessWriter
    {
        private const string FormatMarker = "pef-mechanics";
        private const long FormatVersion = 2;

        /// <summary>The top-level definition lists of a file (section 7.1), in the order they are written.</summary>
        private static readonly string[] DefinitionListKeys = { "chapters", "steps", "transitions", "behaviors", "conditions" };

        /// <summary>The kinds of the lists of <see cref="DefinitionListKeys"/>, at the same index.</summary>
        private static readonly PefEntityKind[] DefinitionKinds =
        {
            PefEntityKind.Chapter, PefEntityKind.Step, PefEntityKind.Transition, PefEntityKind.Behavior, PefEntityKind.Condition
        };

        /// <summary>
        /// Writes the process of <paramref name="document"/>, with its form record, as the root and its parts.
        /// </summary>
        /// <param name="document">The model. Not changed.</param>
        /// <param name="form">The records of slugs, forms and files. Not changed. Its parts are the root's <c>parts</c> list.</param>
        /// <param name="rootFileName">The root's plain file name, the key of the root in the result.</param>
        /// <exception cref="ArgumentNullException">A parameter is null.</exception>
        /// <exception cref="ArgumentException">The root file name is empty.</exception>
        /// <exception cref="PefWriteException">The model cannot be written; nothing is returned.</exception>
        public static PefWriteResult Write(PefDocument document, PefFormRecord form, string rootFileName)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            if (rootFileName == null)
            {
                throw new ArgumentNullException(nameof(rootFileName));
            }

            if (rootFileName.Length == 0)
            {
                throw new ArgumentException("The root file name is empty.", nameof(rootFileName));
            }

            if (document.Process == null)
            {
                throw new PefWriteException(PefWriteErrorKind.NoProcess, "the model holds no process");
            }

            var byGuid = new Dictionary<Guid, Item>();
            var items = Traverse(document, form, byGuid);
            AssignKeys(items);
            CheckLinks(items, byGuid);

            var parts = LayoutParts(items, rootFileName, form.Parts);
            BuildNodes(items, byGuid);

            var builds = GroupByFile(items);
            var files = new List<KeyValuePair<string, byte[]>>();
            foreach (var build in builds.Values)
            {
                var name = build.Location.IsRoot ? rootFileName : build.Location.PartName;
                var node = BuildFile(build, parts);
                files.Add(new KeyValuePair<string, byte[]>(name, PefYamlWriter.WriteBytes(node)));
            }

            return new PefWriteResult(rootFileName, files, parts);
        }

        /// <summary>
        /// Walks the process and the unplaced definitions once, iteratively, and makes one <see cref="Item"/> per entity. Refuses a GUID that
        /// occurs twice (W16).
        /// </summary>
        private static List<Item> Traverse(PefDocument document, PefFormRecord form, Dictionary<Guid, Item> byGuid)
        {
            var items = new List<Item>();
            var unplaced = new List<PefEntity>();
            unplaced.AddRange(document.UnplacedChapters);
            unplaced.AddRange(document.UnplacedSteps);
            unplaced.AddRange(document.UnplacedTransitions);
            unplaced.AddRange(document.UnplacedBehaviors);
            unplaced.AddRange(document.UnplacedConditions);

            var pending = new Stack<Visit>();
            for (var i = unplaced.Count - 1; i >= 0; i--)
            {
                pending.Push(new Visit(unplaced[i], null, true));
            }

            pending.Push(new Visit(document.Process, null, false));

            while (pending.Count > 0)
            {
                var visit = pending.Pop();
                var entity = visit.Entity;
                if (byGuid.ContainsKey(entity.Guid))
                {
                    throw new PefWriteException(
                        PefWriteErrorKind.DuplicateId,
                        "the GUID " + entity.Guid.ToString("D") + " is used by more than one entity");
                }

                var item = new Item(entity, KindOf(entity), visit.Parent, visit.Unplaced);
                form.TryGet(entity.Guid, out var record);
                item.Record = record;
                AssignPlacement(item, form);

                byGuid.Add(entity.Guid, item);
                items.Add(item);

                var children = entity.ChildEntities.ToList();
                for (var i = children.Count - 1; i >= 0; i--)
                {
                    pending.Push(new Visit(children[i], item, false));
                }
            }

            return items;
        }

        /// <summary>
        /// The file and the form of an entity. A definition is written in its recorded file (W27d); an in-place entity in its parent's file.
        /// An unplaced definition is written in its recorded file, or in the root when it has no record. The process is a definition only
        /// when its record names a part; a process recorded as a definition in the root is written in place in the root.
        /// </summary>
        private static void AssignPlacement(Item item, PefFormRecord form)
        {
            var record = item.Record;
            var isDefinitionRecord = record != null && record.Form == PefForm.Definition;

            if (item.Kind == PefEntityKind.Process)
            {
                item.IsDefinition = isDefinitionRecord && !record.File.IsRoot;
                item.File = item.IsDefinition ? LocationOf(record.File) : PefFileLocation.Root;
            }
            else if (item.Unplaced)
            {
                item.IsDefinition = true;
                item.File = isDefinitionRecord ? LocationOf(record.File) : PefFileLocation.Root;
            }
            else if (isDefinitionRecord)
            {
                item.IsDefinition = true;
                item.File = LocationOf(record.File);
            }
            else
            {
                item.IsDefinition = false;
                item.File = item.Parent.File;
            }
        }

        /// <summary>
        /// Gives every entity its key (section 5.5 and W14): the stored slug, or the lower-case GUID. Refuses a slug that breaks the grammar
        /// (BadSlug) or that two entities share (DuplicateSlug).
        /// </summary>
        private static void AssignKeys(List<Item> items)
        {
            var bySlug = new Dictionary<string, Item>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                var slug = item.Record == null ? null : item.Record.Slug;
                if (slug != null)
                {
                    if (!PefKeyGrammar.IsSlug(slug))
                    {
                        throw new PefWriteException(PefWriteErrorKind.BadSlug, "the slug '" + slug + "' does not match the slug grammar");
                    }

                    if (bySlug.ContainsKey(slug))
                    {
                        throw new PefWriteException(PefWriteErrorKind.DuplicateSlug, "the slug '" + slug + "' is used by more than one entity");
                    }

                    bySlug.Add(slug, item);
                }

                item.Slug = slug;
                item.Key = slug ?? item.Entity.Guid.ToString("D");
            }
        }

        /// <summary>
        /// Checks the links (sections 6.1 and 7.2) and sets their keys. <c>startChapter</c> names a chapter of the process; <c>startStep</c>
        /// a step of its chapter; <c>to</c> a step of its transition's chapter (W25c: a step with no chapter needs only a step to exist).
        /// </summary>
        private static void CheckLinks(List<Item> items, Dictionary<Guid, Item> byGuid)
        {
            foreach (var item in items)
            {
                switch (item.Entity)
                {
                    case PefProcess process when process.StartChapter.HasValue:
                        item.LinkKey = LinkKeyOf(
                            byGuid,
                            process.StartChapter.Value,
                            "startChapter",
                            target => target.Kind == PefEntityKind.Chapter && ReferenceEquals(target.Parent, item));
                        break;

                    case PefChapter chapter when chapter.StartStep.HasValue:
                        item.LinkKey = LinkKeyOf(
                            byGuid,
                            chapter.StartStep.Value,
                            "startStep",
                            target => target.Kind == PefEntityKind.Step && ReferenceEquals(target.Parent, item));
                        break;

                    case PefTransition transition when transition.To.HasValue:
                        var owningChapter = item.Parent == null ? null : item.Parent.Parent;
                        item.LinkKey = LinkKeyOf(
                            byGuid,
                            transition.To.Value,
                            "to",
                            target => target.Kind == PefEntityKind.Step
                                && (owningChapter == null || ReferenceEquals(target.Parent, owningChapter)));
                        break;
                }
            }
        }

        private static string LinkKeyOf(Dictionary<Guid, Item> byGuid, Guid target, string linkName, Func<Item, bool> allowed)
        {
            if (!byGuid.TryGetValue(target, out var found))
            {
                throw new PefWriteException(
                    PefWriteErrorKind.Dangling,
                    "the " + linkName + " " + target.ToString("D") + " names no entity of the process");
            }

            if (!allowed(found))
            {
                throw new PefWriteException(
                    PefWriteErrorKind.WrongTarget,
                    "the " + linkName + " " + found.Key + " names an entity it may not name");
            }

            return found.Key;
        }

        /// <summary>
        /// Lays out the root's <c>parts</c> (W27e, W27f). A part is refused (PartUnwritable) when it is written to and is not a plain file
        /// name, lists or is the root, is listed twice, or is unreadable or has a bad name. A loaded part with no entities is dropped. A part
        /// that entities are recorded in but that is not listed is appended, in ordinal order of its name.
        /// </summary>
        private static List<PefPart> LayoutParts(List<Item> items, string rootFileName, IReadOnlyList<PefPart> listed)
        {
            var rootName = NormalizeName(rootFileName);
            var listedByName = new Dictionary<string, PefPart>(StringComparer.Ordinal);
            foreach (var part in listed)
            {
                var name = NormalizeName(part.FileName);
                if (name == rootName)
                {
                    throw new PefWriteException(PefWriteErrorKind.PartUnwritable, "the root lists its own file '" + name + "'");
                }

                if (listedByName.ContainsKey(name))
                {
                    throw new PefWriteException(PefWriteErrorKind.PartUnwritable, "the part '" + name + "' is listed more than once");
                }

                listedByName.Add(name, part);
            }

            var usedParts = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (!item.File.IsRoot)
                {
                    usedParts.Add(item.File.PartName);
                }
            }

            var appended = new List<string>();
            foreach (var name in usedParts)
            {
                if (!IsPlainPartName(name))
                {
                    throw new PefWriteException(
                        PefWriteErrorKind.PartUnwritable,
                        "the part '" + name + "' is not a plain file name in the root's folder");
                }

                if (name == rootName)
                {
                    throw new PefWriteException(PefWriteErrorKind.PartUnwritable, "the root lists its own file '" + name + "'");
                }

                if (listedByName.TryGetValue(name, out var part))
                {
                    if (part.Status != PefPartStatus.Loaded)
                    {
                        throw new PefWriteException(
                            PefWriteErrorKind.PartUnwritable,
                            "the part '" + name + "' is unreadable or has a bad name, so entities cannot be written to it");
                    }
                }
                else
                {
                    appended.Add(name);
                }
            }

            var parts = new List<PefPart>();
            foreach (var part in listed)
            {
                var name = NormalizeName(part.FileName);
                if (part.Status == PefPartStatus.Loaded && !usedParts.Contains(name))
                {
                    continue;
                }

                parts.Add(new PefPart(name, part.Status));
            }

            foreach (var name in appended)
            {
                parts.Add(new PefPart(name, PefPartStatus.Loaded));
            }

            return parts;
        }

        /// <summary>
        /// Builds one mapping per entity, in the key order of section 7.2, with empty child lists written only where section 7.2 says so.
        /// Then the children are wired into their parents: an in-place child as its block, a definition as its include.
        /// </summary>
        private static void BuildNodes(List<Item> items, Dictionary<Guid, Item> byGuid)
        {
            foreach (var item in items)
            {
                item.Node = BuildBlock(item, byGuid);
            }

            foreach (var item in items)
            {
                var lists = item.Entity.ChildLists;
                for (var listIndex = 0; listIndex < lists.Count; listIndex++)
                {
                    var target = item.ListNodes[listIndex];
                    if (target == null)
                    {
                        continue;
                    }

                    foreach (var child in lists[listIndex])
                    {
                        var childItem = byGuid[((PefEntity)child).Guid];
                        target.Add(childItem.IsDefinition ? PefNode.Text("@" + childItem.Key) : childItem.Node);
                    }
                }
            }
        }

        private static PefNode BuildBlock(Item item, Dictionary<Guid, Item> byGuid)
        {
            var node = PefNode.Mapping();
            if (item.Slug != null)
            {
                node.Add("slug", PefNode.Text(item.Slug));
            }
            else
            {
                node.Add("id", PefNode.Text(item.Entity.Guid.ToString("D")));
            }

            switch (item.Entity)
            {
                case PefProcess process:
                    node.Add("name", PefNode.Text(process.Name));
                    if (item.LinkKey != null)
                    {
                        node.Add("startChapter", PefNode.Text(item.LinkKey));
                    }

                    if (process.LocalizationTable != null)
                    {
                        node.Add("localizationTable", PefNode.Text(process.LocalizationTable));
                    }

                    item.ListNodes = new[] { AddSequence(node, "chapters") };
                    break;

                case PefChapter chapter:
                    node.Add("name", PefNode.Text(chapter.Name));
                    if (item.LinkKey != null)
                    {
                        node.Add("startStep", PefNode.Text(item.LinkKey));
                    }

                    item.ListNodes = new[] { AddSequence(node, "steps") };
                    break;

                case PefStep step:
                    node.Add("name", PefNode.Text(step.Name));
                    if (!string.IsNullOrEmpty(step.Kind))
                    {
                        node.Add("kind", PefNode.Text(step.Kind));
                    }

                    if (!string.IsNullOrEmpty(step.Description))
                    {
                        node.Add("description", PefNode.Text(step.Description));
                    }

                    if (step.Unlock.Count > 0)
                    {
                        var unlock = AddSequence(node, "unlock");
                        foreach (var entry in step.Unlock)
                        {
                            unlock.Add(UnlockNode(entry));
                        }
                    }

                    var behaviors = AddSequence(node, "behaviors");
                    PefNode transitions = null;
                    if (step.Transitions.Count > 0)
                    {
                        transitions = AddSequence(node, "transitions");
                    }

                    item.ListNodes = new[] { behaviors, transitions };
                    break;

                case PefTransition transition:
                    if (item.LinkKey != null)
                    {
                        node.Add("to", PefNode.Text(item.LinkKey));
                    }

                    item.ListNodes = new[] { AddSequence(node, "conditions") };
                    break;

                case PefBehavior behavior:
                    node.Add("type", PefNode.Text(behavior.Type));
                    node.Add("name", PefNode.Text(behavior.Name));
                    if (behavior.Params.Count > 0)
                    {
                        node.Add("params", CopyParams(behavior.Params, byGuid));
                    }

                    PefNode childBehaviors = null;
                    PefNode chapters = null;
                    if (behavior.Behaviors.Count > 0)
                    {
                        childBehaviors = AddSequence(node, "behaviors");
                    }

                    if (behavior.Chapters.Count > 0)
                    {
                        chapters = AddSequence(node, "chapters");
                    }

                    item.ListNodes = new[] { childBehaviors, chapters };
                    break;

                case PefCondition condition:
                    node.Add("type", PefNode.Text(condition.Type));
                    node.Add("name", PefNode.Text(condition.Name));
                    if (condition.Params.Count > 0)
                    {
                        node.Add("params", CopyParams(condition.Params, byGuid));
                    }

                    item.ListNodes = Array.Empty<PefNode>();
                    break;

                default:
                    throw new InvalidOperationException("The entity " + item.Entity.GetType().Name + " is not known to the writer.");
            }

            return node;
        }

        private static PefNode AddSequence(PefNode mapping, string key)
        {
            var sequence = PefNode.Sequence();
            mapping.Add(key, sequence);
            return sequence;
        }

        /// <summary>
        /// An unlock entry (section 10.4): <c>objects</c> and <c>properties</c>, both always written, in the order the model holds them.
        /// </summary>
        private static PefNode UnlockNode(PefUnlockEntry entry)
        {
            var mapping = PefNode.Mapping();
            var objects = PefNode.Sequence();
            foreach (var objectReference in entry.Objects)
            {
                objects.Add(PefNode.Text(objectReference));
            }

            mapping.Add("objects", objects);

            var properties = PefNode.Sequence();
            foreach (var property in entry.Properties)
            {
                properties.Add(PefNode.Text(property));
            }

            mapping.Add("properties", properties);
            return mapping;
        }

        /// <summary>
        /// A copy of a parameter mapping in block style (section 11.3), with every string value written as section 6.2 says (W25a). Iterative.
        /// </summary>
        private static PefNode CopyParams(PefNode source, Dictionary<Guid, Item> byGuid)
        {
            var root = CopyNode(source, byGuid);
            var pending = new Stack<KeyValuePair<PefNode, PefNode>>();
            pending.Push(new KeyValuePair<PefNode, PefNode>(source, root));

            while (pending.Count > 0)
            {
                var pair = pending.Pop();
                var from = pair.Key;
                var to = pair.Value;
                if (from.Kind == PefNodeKind.Mapping)
                {
                    for (var i = 0; i < from.Count; i++)
                    {
                        var child = from.ValueAt(i);
                        var copy = CopyNode(child, byGuid);
                        to.Add(from.Keys[i], copy);
                        pending.Push(new KeyValuePair<PefNode, PefNode>(child, copy));
                    }
                }
                else if (from.Kind == PefNodeKind.Sequence)
                {
                    foreach (var child in from.Items)
                    {
                        var copy = CopyNode(child, byGuid);
                        to.Add(copy);
                        pending.Push(new KeyValuePair<PefNode, PefNode>(child, copy));
                    }
                }
            }

            return root;
        }

        private static PefNode CopyNode(PefNode node, Dictionary<Guid, Item> byGuid)
        {
            switch (node.Kind)
            {
                case PefNodeKind.Mapping:
                    return PefNode.Mapping();
                case PefNodeKind.Sequence:
                    return PefNode.Sequence();
                case PefNodeKind.Text:
                    return PefNode.Text(ParameterText(node.AsText, byGuid));
                case PefNodeKind.Boolean:
                    return PefNode.Bool(node.AsBool);
                case PefNodeKind.Integer:
                    return PefNode.Integer(node.AsInteger);
                case PefNodeKind.Float:
                    return PefNode.Float(node.AsFloat);
                default:
                    throw new InvalidOperationException("The node kind " + node.Kind + " is not known to the writer.");
            }
        }

        /// <summary>
        /// A string of a parameter (W28a). The GUID of a process entity is an entity reference, written <c>"@key"</c> (W27c). Any other text is
        /// written exactly as the model holds it, GUID-shaped or not. Text that starts with <c>@</c> is doubled (section 6.2).
        /// </summary>
        private static string ParameterText(string text, Dictionary<Guid, Item> byGuid)
        {
            if (PefKeyGrammar.TryParseGuid(text, out var guid) && byGuid.TryGetValue(guid, out var target))
            {
                return "@" + target.Key;
            }

            return text.StartsWith("@", StringComparison.Ordinal) ? "@" + text : text;
        }

        /// <summary>
        /// Collects the entities of each file. Definitions go to the list of their kind in their file, sorted by section 13.4; the process
        /// goes to its file (or the root's include). The root build always exists.
        /// </summary>
        private static Dictionary<PefFileLocation, FileBuild> GroupByFile(List<Item> items)
        {
            var builds = new Dictionary<PefFileLocation, FileBuild>();
            var rootBuild = new FileBuild(PefFileLocation.Root);
            builds.Add(PefFileLocation.Root, rootBuild);

            foreach (var item in items)
            {
                if (!builds.TryGetValue(item.File, out var build))
                {
                    build = new FileBuild(item.File);
                    builds.Add(item.File, build);
                }

                if (item.Kind == PefEntityKind.Process)
                {
                    build.Process = item.Node;
                    if (item.IsDefinition)
                    {
                        rootBuild.Process = PefNode.Text("@" + item.Key);
                    }
                }
                else if (item.IsDefinition)
                {
                    build.Definitions[IndexOf(item.Kind)].Add(item);
                }

                if (item.Slug != null)
                {
                    build.Identified.Add(item);
                }
            }

            foreach (var build in builds.Values)
            {
                foreach (var list in build.Definitions)
                {
                    list.Sort(CompareKeys);
                }
            }

            return builds;
        }

        private static PefNode BuildFile(FileBuild build, List<PefPart> parts)
        {
            var root = PefNode.Mapping();
            root.Add("format", PefNode.Text(FormatMarker));
            root.Add("version", PefNode.Integer(FormatVersion));

            if (build.Location.IsRoot && parts.Count > 0)
            {
                var listed = AddSequence(root, "parts");
                foreach (var part in parts)
                {
                    listed.Add(PefNode.Text(part.FileName));
                }
            }

            if (build.Process != null)
            {
                root.Add("process", build.Process);
            }

            for (var i = 0; i < DefinitionKinds.Length; i++)
            {
                var definitions = build.Definitions[i];
                if (definitions.Count == 0)
                {
                    continue;
                }

                var list = AddSequence(root, DefinitionListKeys[i]);
                foreach (var definition in definitions)
                {
                    list.Add(definition.Node);
                }
            }

            if (build.Identified.Count > 0)
            {
                var table = PefNode.Mapping();
                foreach (var item in build.Identified.OrderBy(entry => entry.Slug, StringComparer.Ordinal))
                {
                    table.Add(item.Slug, PefNode.Text(item.Entity.Guid.ToString("D")));
                }

                root.Add("ids", table);
            }

            return root;
        }

        /// <summary>
        /// Section 13.4: entities with a slug first, in byte order of the slug (the slugs are ASCII), then entities with an <c>id</c>, in order of
        /// the lower-case GUID text.
        /// </summary>
        private static int CompareKeys(Item left, Item right)
        {
            var leftHasSlug = left.Slug != null;
            var rightHasSlug = right.Slug != null;
            if (leftHasSlug != rightHasSlug)
            {
                return leftHasSlug ? -1 : 1;
            }

            return string.CompareOrdinal(left.Key, right.Key);
        }

        private static int IndexOf(PefEntityKind kind)
        {
            for (var i = 0; i < DefinitionKinds.Length; i++)
            {
                if (DefinitionKinds[i] == kind)
                {
                    return i;
                }
            }

            throw new InvalidOperationException("A " + kind + " is not a definition list kind.");
        }

        private static PefEntityKind KindOf(PefEntity entity)
        {
            switch (entity)
            {
                case PefProcess _:
                    return PefEntityKind.Process;
                case PefChapter _:
                    return PefEntityKind.Chapter;
                case PefStep _:
                    return PefEntityKind.Step;
                case PefTransition _:
                    return PefEntityKind.Transition;
                case PefBehavior _:
                    return PefEntityKind.Behavior;
                case PefCondition _:
                    return PefEntityKind.Condition;
                default:
                    throw new InvalidOperationException("The entity " + entity.GetType().Name + " is not known to the writer.");
            }
        }

        private static PefFileLocation LocationOf(PefFileLocation location)
        {
            return location.IsRoot ? PefFileLocation.Root : PefFileLocation.Part(NormalizeName(location.PartName));
        }

        /// <summary>
        /// The name in Unicode Normalization Form C (spec section 9.2). A name that cannot be normalised is returned as it is and then fails
        /// <see cref="IsPlainPartName"/>.
        /// </summary>
        private static string NormalizeName(string name)
        {
            try
            {
                return name.Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                return name;
            }
        }

        /// <summary>
        /// A plain file name for a part (spec section 9.2 and W24c): not empty, no <c>/</c>, <c>\</c>, <c>:</c> or NUL, not <c>.</c> or <c>..</c>,
        /// and no lone surrogate.
        /// </summary>
        internal static bool IsPlainPartName(string name)
        {
            if (string.IsNullOrEmpty(name) || name == "." || name == "..")
            {
                return false;
            }

            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (c == '/' || c == '\\' || c == ':' || c == '\0')
                {
                    return false;
                }

                if (char.IsHighSurrogate(c) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1]))
                {
                    i++;
                    continue;
                }

                if (char.IsSurrogate(c))
                {
                    return false;
                }
            }

            return true;
        }

        private struct Visit
        {
            public Visit(PefEntity entity, Item parent, bool unplaced)
            {
                Entity = entity;
                Parent = parent;
                Unplaced = unplaced;
            }

            public PefEntity Entity { get; }

            public Item Parent { get; }

            public bool Unplaced { get; }
        }

        /// <summary>
        /// The writer's view of one entity: its kind, tree parent, record, form and file, key, and the block built for it.
        /// </summary>
        private sealed class Item
        {
            public Item(PefEntity entity, PefEntityKind kind, Item parent, bool unplaced)
            {
                Entity = entity;
                Kind = kind;
                Parent = parent;
                Unplaced = unplaced;
            }

            public PefEntity Entity { get; }

            public PefEntityKind Kind { get; }

            /// <summary>The tree parent, or null for the process and for unplaced roots.</summary>
            public Item Parent { get; }

            /// <summary>True for a root of the unplaced definitions.</summary>
            public bool Unplaced { get; }

            /// <summary>The record of the GUID, or null.</summary>
            public PefFormEntry Record { get; set; }

            /// <summary>True when the entity is written as a top-level definition and included where it sits.</summary>
            public bool IsDefinition { get; set; }

            /// <summary>The file the entity's block is written in.</summary>
            public PefFileLocation File { get; set; }

            /// <summary>The stored slug, or null.</summary>
            public string Slug { get; set; }

            /// <summary>The slug, or the lower-case GUID text when there is none.</summary>
            public string Key { get; set; }

            /// <summary>The key of the link target of <c>startChapter</c>, <c>startStep</c> or <c>to</c>, or null.</summary>
            public string LinkKey { get; set; }

            /// <summary>The block of the entity.</summary>
            public PefNode Node { get; set; }

            /// <summary>The child lists of the block, by the index of <see cref="PefEntity.ChildLists"/>; null when left out.</summary>
            public PefNode[] ListNodes { get; set; }
        }

        /// <summary>
        /// The contents of one file: the process block or the include of the process, the definitions of each list, and the entities
        /// with a slug written there.
        /// </summary>
        private sealed class FileBuild
        {
            public FileBuild(PefFileLocation location)
            {
                Location = location;
                for (var i = 0; i < DefinitionKinds.Length; i++)
                {
                    Definitions.Add(new List<Item>());
                }
            }

            public PefFileLocation Location { get; }

            public PefNode Process { get; set; }

            public List<List<Item>> Definitions { get; } = new List<List<Item>>();

            public List<Item> Identified { get; } = new List<Item>();
        }
    }
}
