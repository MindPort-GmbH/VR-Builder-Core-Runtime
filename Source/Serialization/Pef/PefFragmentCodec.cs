// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Writes and reads the internal YAML fragments used by clone and clipboard (plan 6.2, "Fragments").
    /// </summary>
    /// <remarks>
    /// A fragment is one YAML document:
    /// <code>
    /// format: vrbuilder-fragment
    /// version: 1
    /// kind: step | chapter | process | behavior | condition | transition
    /// root: GUID of the subject
    /// tree: the subject as pef nodes (the keys of pef files, see the mapper)
    /// collections: [{step, behaviors, transitions}] (collection identifiers, which pef does not store)
    /// positions: [{id, position | entry, view, lastStep}] (editor positions of steps and chapters)
    /// </code>
    /// The subject is mapped with the pef mapper, inside a wrapper that only exists in memory. A target outside the subject is written as its
    /// GUID and read back as a plain reference (its object is set by the caller, e.g. the cloner).
    /// </remarks>
    internal static class PefFragmentCodec
    {
        internal const string FormatName = "vrbuilder-fragment";
        internal const int FormatVersion = 1;

        private const string FragmentName = "Fragment";

        /// <summary>
        /// Writes the subject as fragment text.
        /// </summary>
        /// <param name="subject">A process, chapter, step, transition, condition or behaviour.</param>
        /// <param name="registry">The type keys. A type without a key refuses the write (named by the mapper).</param>
        /// <param name="form">The record of the document the subject belongs to, or null. It is not changed.</param>
        /// <param name="exportedForm">The record after the write, with the parameter order that was written.</param>
        /// <param name="resources">The editor's locator of resources and assets, or null (runtime): a resource is then written under its own
        /// fragment path, as before.</param>
        public static string Write(IEntity subject, ProcessTypeRegistry registry, PefFormRecord form, out PefFormRecord exportedForm,
            IPefResourceLocator resources = null)
        {
            if (subject == null)
            {
                throw new ArgumentNullException(nameof(subject));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            string kind = KindOf(subject);
            // The callbacks of the subject run before any of its values is read (plan W46).
            PefSerializationCallbacks.RunSerializing(subject);
            IProcess wrapper = WrapForExport(subject);
            PefMappingExport export = PefProcessMapper.ToDocument(wrapper, registry, resources ?? PefFragmentResources.Instance, form, externalReferences: true);
            exportedForm = export.Form;
            // A resource that has no project file is written under its key and reported, which is not lossy (W52b), so it does not refuse.
            PefMessage lossy = export.Messages.FirstOrDefault(message => message.Code != PefResourceValues.ResourceCode);
            if (lossy != null)
            {
                // The mapper left something out (plan W29, W45a): a fragment copy must never be lossy.
                throw new PefFragmentNotExpressibleException("The export would leave out: " + lossy.ToString());
            }

            PefEntity root = export.Document.Process.EnumerateSubtree().First(entity => entity.Guid == subject.Id);
            HashSet<Guid> inTree = new HashSet<Guid>(root.EnumerateSubtree().Select(entity => entity.Guid));

            PefNode document = PefNode.Mapping();
            document.Add("format", PefNode.Text(FormatName));
            document.Add("version", PefNode.Integer(FormatVersion));
            document.Add("kind", PefNode.Text(kind));
            document.Add("root", PefNode.Text(GuidText(subject.Id)));
            document.Add("tree", EntityNode(root));
            document.Add("collections", CollectionNodes(wrapper, inTree));
            document.Add("positions", PositionNodes(wrapper, inTree));
            document.Add("metadata", MetadataNodes(wrapper, inTree));
            return PefYamlWriter.WriteText(document);
        }

        /// <summary>
        /// Reads fragment text. Any error of the import refuses the read. Placeholders (unknown types) are allowed and listed.
        /// </summary>
        /// <exception cref="InvalidDataException">The text is not a fragment of this version, or it does not load.</exception>
        public static IEntity Read(string text, ProcessTypeRegistry registry, out IReadOnlyList<string> placeholders, out PefFormRecord form,
            IPefResourceLocator resources = null)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            PefNode document = ReadDocument(text);
            if (Text(document, "format", true) != FormatName)
            {
                throw Refuse("the format is not " + FormatName + ".");
            }

            if (Integer(document, "version") != FormatVersion)
            {
                throw Refuse("the version " + Integer(document, "version") + " is not supported.");
            }

            string kind = Text(document, "kind", true);
            Guid rootId = GuidOf(document, "root", true);
            PefNode tree = Required(document, "tree", PefNodeKind.Mapping);
            PefEntity subject = ReadSubject(tree, kind);
            if (subject.Guid != rootId)
            {
                throw Refuse("the root " + GuidText(rootId) + " is not the entity of the tree.");
            }

            PefDocument pef = new PefDocument { Process = WrapForImport(subject, kind) };
            PefMappingImport import = PefProcessMapper.ToProcess(pef, null, registry, resources ?? PefFragmentResources.Instance, null, externalReferences: true);
            if (import.Process == null || import.Failures.Count > 0)
            {
                throw new InvalidDataException("The fragment does not load:" + Environment.NewLine
                    + string.Join(Environment.NewLine, import.Failures.Select(failure => failure.ToString())));
            }

            Dictionary<Guid, IEntity> index = PefProcessMapper.Shared.Walk(import.Process).ToDictionary(entity => entity.Id);
            RestoreCollections(document, index);
            RestorePositions(document, index);
            RestoreMetadata(document, index);

            if (!index.TryGetValue(rootId, out IEntity entity))
            {
                throw Refuse("the root " + GuidText(rootId) + " was not loaded.");
            }

            // The callbacks run once the collections, positions and metadata are restored, as JSON runs them after a load (plan W46).
            PefSerializationCallbacks.RunDeserialized(entity);

            placeholders = import.Placeholders.Select(message => message.ToString()).ToList().AsReadOnly();
            form = import.Form;
            return entity;
        }

        /// <summary>
        /// True when the text starts (after white space and an optional byte order mark) with the fragment header line.
        /// </summary>
        public static bool IsFragmentText(string text)
        {
            if (text == null)
            {
                return false;
            }

            string trimmed = text.TrimStart('﻿', ' ', '\t', '\r', '\n');
            return trimmed.StartsWith("format:", StringComparison.Ordinal);
        }

        private static string KindOf(IEntity subject)
        {
            switch (subject)
            {
                case IProcess _: return "process";
                case IChapter _: return "chapter";
                case IStep _: return "step";
                case ITransition _: return "transition";
                case ICondition _: return "condition";
                case IBehavior _: return "behavior";
                default: throw new ArgumentException("The entity '" + subject.GetType().FullName + "' cannot be written as a fragment.", nameof(subject));
            }
        }

        /// <summary>
        /// The subject inside a process that exists only for the export. Adding the subject to a list of the wrapper does not change the subject.
        /// </summary>
        private static IProcess WrapForExport(IEntity subject)
        {
            switch (subject)
            {
                case IProcess process:
                    return process;
                case IChapter chapter:
                    return new Process(FragmentName, chapter);
                case IStep step:
                    return new Process(FragmentName, new Chapter(FragmentName, step));
                case IBehavior behavior:
                    {
                        Step holder = new Step(FragmentName);
                        holder.Data.Behaviors.Data.Behaviors.Add(behavior);
                        return new Process(FragmentName, new Chapter(FragmentName, holder));
                    }
                case ITransition transition:
                    {
                        Step holder = new Step(FragmentName);
                        holder.Data.Transitions.Data.Transitions.Add(transition);
                        return new Process(FragmentName, new Chapter(FragmentName, holder));
                    }
                case ICondition condition:
                    {
                        Transition holder = new Transition();
                        holder.Data.Conditions.Add(condition);
                        Step step = new Step(FragmentName);
                        step.Data.Transitions.Data.Transitions.Add(holder);
                        return new Process(FragmentName, new Chapter(FragmentName, step));
                    }
                default:
                    throw new ArgumentException("The entity '" + subject.GetType().FullName + "' cannot be written as a fragment.", nameof(subject));
            }
        }

        /// <summary>
        /// The pef document of a read subject: the subject sits in a wrapper of the kind it needs (process, chapter, step), built in memory.
        /// </summary>
        private static PefProcess WrapForImport(PefEntity subject, string kind)
        {
            switch (kind)
            {
                case "process":
                    return (PefProcess)subject;
            }

            PefProcess process = new PefProcess(Guid.NewGuid()) { Name = FragmentName };

            if (subject is PefChapter pefChapter)
            {
                process.Chapters.Add(pefChapter);
                return process;
            }

            // A step is the subject itself, placed in a wrapper chapter. Other kinds get a wrapper step that holds them.
            PefChapter chapter = new PefChapter(Guid.NewGuid()) { Name = FragmentName };
            PefStep step;
            if (subject is PefStep pefStep)
            {
                step = pefStep;
            }
            else
            {
                step = new PefStep(Guid.NewGuid()) { Name = FragmentName };
                switch (subject)
                {
                    case PefBehavior behavior:
                        step.Behaviors.Add(behavior);
                        break;
                    case PefTransition transition:
                        step.Transitions.Add(transition);
                        break;
                    case PefCondition condition:
                        PefTransition holder = new PefTransition(Guid.NewGuid());
                        holder.Conditions.Add(condition);
                        step.Transitions.Add(holder);
                        break;
                    default:
                        throw Refuse("the subject '" + subject.GetType().Name + "' is not a fragment subject.");
                }
            }

            chapter.StartStep = step.Guid;
            chapter.Steps.Add(step);
            process.Chapters.Add(chapter);
            return process;
        }

        private static PefEntity ReadSubject(PefNode tree, string kind)
        {
            switch (kind)
            {
                case "process": return ReadProcess(tree);
                case "chapter": return ReadChapter(tree);
                case "step": return ReadStep(tree);
                case "transition": return ReadTransition(tree);
                case "condition": return ReadCondition(tree);
                case "behavior": return ReadBehavior(tree);
                default: throw Refuse("the kind '" + kind + "' is not known.");
            }
        }

        #region Writing

        private static PefNode EntityNode(PefEntity entity)
        {
            switch (entity)
            {
                case PefProcess process:
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("id", PefNode.Text(GuidText(process.Guid)));
                        AddText(node, "name", process.Name);
                        AddText(node, "localizationTable", process.LocalizationTable);
                        if (process.StartChapter.HasValue)
                        {
                            node.Add("startChapter", PefNode.Text(GuidText(process.StartChapter.Value)));
                        }

                        node.Add("chapters", Sequence(process.Chapters.Select(item => EntityNode(item))));
                        return node;
                    }

                case PefChapter chapter:
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("id", PefNode.Text(GuidText(chapter.Guid)));
                        AddText(node, "name", chapter.Name);
                        if (chapter.StartStep.HasValue)
                        {
                            node.Add("startStep", PefNode.Text(GuidText(chapter.StartStep.Value)));
                        }

                        node.Add("steps", Sequence(chapter.Steps.Select(item => EntityNode(item))));
                        return node;
                    }

                case PefStep step:
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("id", PefNode.Text(GuidText(step.Guid)));
                        AddText(node, "name", step.Name);
                        AddText(node, "kind", step.Kind);
                        AddText(node, "description", step.Description);
                        node.Add("unlock", Sequence(step.Unlock.Select(UnlockNode)));
                        node.Add("behaviors", Sequence(step.Behaviors.Select(item => EntityNode(item))));
                        node.Add("transitions", Sequence(step.Transitions.Select(item => EntityNode(item))));
                        return node;
                    }

                case PefTransition transition:
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("id", PefNode.Text(GuidText(transition.Guid)));
                        if (transition.To.HasValue)
                        {
                            node.Add("to", PefNode.Text(GuidText(transition.To.Value)));
                        }

                        node.Add("conditions", Sequence(transition.Conditions.Select(item => EntityNode(item))));
                        return node;
                    }

                case PefBehavior behavior:
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("id", PefNode.Text(GuidText(behavior.Guid)));
                        node.Add("type", PefNode.Text(behavior.Type));
                        AddText(node, "name", behavior.Name);
                        node.Add("params", ParamsNode(behavior.Params));
                        node.Add("behaviors", Sequence(behavior.Behaviors.Select(item => EntityNode(item))));
                        node.Add("chapters", Sequence(behavior.Chapters.Select(item => EntityNode(item))));
                        return node;
                    }

                case PefCondition condition:
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("id", PefNode.Text(GuidText(condition.Guid)));
                        node.Add("type", PefNode.Text(condition.Type));
                        AddText(node, "name", condition.Name);
                        node.Add("params", ParamsNode(condition.Params));
                        return node;
                    }

                default:
                    throw new InvalidOperationException("The pef entity '" + entity.GetType().Name + "' has no fragment form.");
            }
        }

        private static PefNode UnlockNode(PefUnlockEntry entry)
        {
            PefNode node = PefNode.Mapping();
            node.Add("objects", Sequence(entry.Objects.Select(PefNode.Text)));
            node.Add("properties", Sequence(entry.Properties.Select(PefNode.Text)));
            return node;
        }

        private static PefNode ParamsNode(PefNode parameters)
        {
            return parameters == null ? PefNode.Mapping() : PefNodeCopy.Clone(parameters);
        }

        private static PefNode CollectionNodes(IProcess wrapper, HashSet<Guid> inTree)
        {
            PefNode list = PefNode.Sequence();
            foreach (IStep step in PefProcessMapper.Shared.Walk(wrapper).OfType<IStep>().Where(step => inTree.Contains(step.Id)))
            {
                PefNode node = PefNode.Mapping();
                node.Add("step", PefNode.Text(GuidText(step.Id)));
                node.Add("behaviors", PefNode.Text(GuidText(step.Data.Behaviors.Id)));
                node.Add("transitions", PefNode.Text(GuidText(step.Data.Transitions.Id)));
                list.Add(node);
            }

            return list;
        }

        private static PefNode PositionNodes(IProcess wrapper, HashSet<Guid> inTree)
        {
            PefNode list = PefNode.Sequence();
            foreach (IEntity entity in PefProcessMapper.Shared.Walk(wrapper).Where(entity => inTree.Contains(entity.Id)))
            {
                PefNode node = PefNode.Mapping();
                switch (entity)
                {
                    case Step step when step.StepMetadata != null:
                        node.Add("id", PefNode.Text(GuidText(step.Id)));
                        node.Add("position", Vector(step.StepMetadata.Position.x, step.StepMetadata.Position.y));
                        break;
                    case Chapter chapter when chapter.ChapterMetadata != null:
                        {
                            ChapterMetadata metadata = chapter.ChapterMetadata;
                            node.Add("id", PefNode.Text(GuidText(chapter.Id)));
                            node.Add("entry", Vector(metadata.EntryNodePosition.x, metadata.EntryNodePosition.y));
                            if (metadata.ViewTransform != null)
                            {
                                PefNode view = PefNode.Mapping();
                                view.Add("position", Vector(metadata.ViewTransform.Position.x, metadata.ViewTransform.Position.y, metadata.ViewTransform.Position.z));
                                view.Add("scale", Vector(metadata.ViewTransform.Scale.x, metadata.ViewTransform.Scale.y, metadata.ViewTransform.Scale.z));
                                node.Add("view", view);
                            }

                            if (metadata.LastSelectedStep != null && inTree.Contains(metadata.LastSelectedStep.Id))
                            {
                                node.Add("lastStep", PefNode.Text(GuidText(metadata.LastSelectedStep.Id)));
                            }

                            break;
                        }

                    default:
                        continue;
                }

                list.Add(node);
            }

            return list;
        }

        private static PefNode Vector(params float[] values)
        {
            PefNode list = PefNode.Sequence(flow: true);
            foreach (float value in values)
            {
                if (!float.IsFinite(value))
                {
                    throw new InvalidOperationException("A position of an entity is not a finite number, so the fragment cannot be written.");
                }

                list.Add(PefNode.Float(value));
            }

            return list;
        }

        private static PefNode Sequence(IEnumerable<PefNode> items)
        {
            PefNode list = PefNode.Sequence();
            foreach (PefNode item in items)
            {
                list.Add(item);
            }

            return list;
        }

        private static void AddText(PefNode node, string key, string value)
        {
            if (value != null)
            {
                node.Add(key, PefNode.Text(value));
            }
        }

        private static string GuidText(Guid guid)
        {
            return guid.ToString("D").ToLowerInvariant();
        }

        #endregion

        #region Reading

        private static PefNode ReadDocument(string text)
        {
            try
            {
                return PefYamlReader.ReadText(text.TrimStart('﻿'));
            }
            catch (PefSyntaxException exception)
            {
                throw new InvalidDataException("The fragment is not valid YAML: " + exception.Message, exception);
            }
        }

        private static PefProcess ReadProcess(PefNode node)
        {
            PefProcess process = new PefProcess(GuidOf(node, "id", true))
            {
                Name = Text(node, "name"),
                LocalizationTable = Text(node, "localizationTable")
            };
            process.StartChapter = Optional(node, "startChapter");
            foreach (PefNode child in Items(node, "chapters"))
            {
                process.Chapters.Add(ReadChapter(child));
            }

            return process;
        }

        private static PefChapter ReadChapter(PefNode node)
        {
            PefChapter chapter = new PefChapter(GuidOf(node, "id", true)) { Name = Text(node, "name") };
            chapter.StartStep = Optional(node, "startStep");
            foreach (PefNode child in Items(node, "steps"))
            {
                chapter.Steps.Add(ReadStep(child));
            }

            return chapter;
        }

        private static PefStep ReadStep(PefNode node)
        {
            PefStep step = new PefStep(GuidOf(node, "id", true))
            {
                Name = Text(node, "name"),
                Kind = Text(node, "kind"),
                Description = Text(node, "description")
            };
            foreach (PefNode entry in Items(node, "unlock"))
            {
                PefUnlockEntry unlock = new PefUnlockEntry();
                foreach (PefNode item in Items(entry, "objects"))
                {
                    unlock.Objects.Add(TextOf(item, "objects"));
                }

                foreach (PefNode item in Items(entry, "properties"))
                {
                    unlock.Properties.Add(TextOf(item, "properties"));
                }

                step.Unlock.Add(unlock);
            }

            foreach (PefNode child in Items(node, "behaviors"))
            {
                step.Behaviors.Add(ReadBehavior(child));
            }

            foreach (PefNode child in Items(node, "transitions"))
            {
                step.Transitions.Add(ReadTransition(child));
            }

            return step;
        }

        private static PefTransition ReadTransition(PefNode node)
        {
            PefTransition transition = new PefTransition(GuidOf(node, "id", true));
            transition.To = Optional(node, "to");
            foreach (PefNode child in Items(node, "conditions"))
            {
                transition.Conditions.Add(ReadCondition(child));
            }

            return transition;
        }

        private static PefBehavior ReadBehavior(PefNode node)
        {
            PefBehavior behavior = new PefBehavior(GuidOf(node, "id", true))
            {
                Type = Text(node, "type", true),
                Name = Text(node, "name"),
                Params = Parameters(node)
            };
            foreach (PefNode child in Items(node, "behaviors"))
            {
                behavior.Behaviors.Add(ReadBehavior(child));
            }

            foreach (PefNode child in Items(node, "chapters"))
            {
                behavior.Chapters.Add(ReadChapter(child));
            }

            return behavior;
        }

        private static PefCondition ReadCondition(PefNode node)
        {
            return new PefCondition(GuidOf(node, "id", true))
            {
                Type = Text(node, "type", true),
                Name = Text(node, "name"),
                Params = Parameters(node)
            };
        }

        private static PefNode Parameters(PefNode node)
        {
            if (!node.TryGet("params", out PefNode parameters))
            {
                return PefNode.Mapping();
            }

            if (parameters.Kind != PefNodeKind.Mapping)
            {
                throw Refuse("the params of an entity are not a mapping.");
            }

            return parameters;
        }

        private static void RestoreCollections(PefNode document, Dictionary<Guid, IEntity> index)
        {
            foreach (PefNode entry in Items(document, "collections"))
            {
                Guid stepId = GuidOf(entry, "step", true);
                if (!(index.TryGetValue(stepId, out IEntity stepEntity) && stepEntity is IStep step))
                {
                    throw Refuse("a collection names the step " + GuidText(stepId) + ", which is not in the fragment.");
                }

                PefProcessMapper.Shared.Restore((IEntity)step.Data.Behaviors, GuidOf(entry, "behaviors", true));
                PefProcessMapper.Shared.Restore((IEntity)step.Data.Transitions, GuidOf(entry, "transitions", true));
            }
        }

        private static void RestorePositions(PefNode document, Dictionary<Guid, IEntity> index)
        {
            foreach (PefNode entry in Items(document, "positions"))
            {
                Guid id = GuidOf(entry, "id", true);
                if (!index.TryGetValue(id, out IEntity entity))
                {
                    throw Refuse("a position names " + GuidText(id) + ", which is not in the fragment.");
                }

                if (entity is Step step && entry.TryGet("position", out PefNode position))
                {
                    if (step.StepMetadata == null)
                    {
                        throw Refuse("the step " + GuidText(id) + " has no step metadata to hold its position.");
                    }

                    float[] values = Floats(position, 2);
                    step.StepMetadata.Position = new Vector2(values[0], values[1]);
                }

                if (entity is Chapter chapter)
                {
                    if (chapter.ChapterMetadata == null)
                    {
                        throw Refuse("the chapter " + GuidText(id) + " has no chapter metadata to hold its positions.");
                    }

                    if (entry.TryGet("entry", out PefNode entryPosition))
                    {
                        float[] values = Floats(entryPosition, 2);
                        chapter.ChapterMetadata.EntryNodePosition = new Vector2(values[0], values[1]);
                    }

                    if (entry.TryGet("view", out PefNode view))
                    {
                        float[] position3 = Floats(Required(view, "position", PefNodeKind.Sequence), 3);
                        float[] scale3 = Floats(Required(view, "scale", PefNodeKind.Sequence), 3);
                        chapter.ChapterMetadata.ViewTransform = new ViewTransform(
                            new Vector3(position3[0], position3[1], position3[2]),
                            new Vector3(scale3[0], scale3[1], scale3[2]));
                    }

                    Guid? lastStep = Optional(entry, "lastStep");
                    if (lastStep.HasValue && index.TryGetValue(lastStep.Value, out IEntity last) && last is IStep lastStepEntity)
                    {
                        chapter.ChapterMetadata.LastSelectedStep = lastStepEntity;
                    }
                }
            }
        }

        private static float[] Floats(PefNode list, int count)
        {
            if (list.Kind != PefNodeKind.Sequence || list.Count != count)
            {
                throw Refuse("a position has " + list.Count + " numbers where " + count + " are needed.");
            }

            float[] values = new float[count];
            for (int i = 0; i < count; i++)
            {
                PefNode item = list.Items[i];
                if (item.Kind != PefNodeKind.Float && item.Kind != PefNodeKind.Integer)
                {
                    throw Refuse("a position holds a value that is not a number.");
                }

                values[i] = item.Kind == PefNodeKind.Float ? (float)item.AsFloat : item.AsInteger;
            }

            return values;
        }

        private static PefNode Required(PefNode node, string key, PefNodeKind kind)
        {
            if (!node.TryGet(key, out PefNode value) || value.Kind != kind)
            {
                throw Refuse("the key '" + key + "' is missing or has the wrong kind.");
            }

            return value;
        }

        private static IEnumerable<PefNode> Items(PefNode node, string key)
        {
            if (!node.TryGet(key, out PefNode list))
            {
                return Enumerable.Empty<PefNode>();
            }

            if (list.Kind != PefNodeKind.Sequence)
            {
                throw Refuse("the key '" + key + "' is not a sequence.");
            }

            return list.Items;
        }

        private static string TextOf(PefNode node, string key)
        {
            if (node.Kind != PefNodeKind.Text)
            {
                throw Refuse("an item of '" + key + "' is not text.");
            }

            return node.AsText;
        }

        private static string Text(PefNode node, string key, bool required = false)
        {
            if (!node.TryGet(key, out PefNode value))
            {
                if (required)
                {
                    throw Refuse("the key '" + key + "' is missing.");
                }

                return null;
            }

            return TextOf(value, key);
        }

        private static Guid GuidOf(PefNode node, string key, bool required)
        {
            Guid? value = Optional(node, key);
            if (!value.HasValue)
            {
                if (required)
                {
                    throw Refuse("the key '" + key + "' is missing.");
                }

                return System.Guid.Empty;
            }

            return value.Value;
        }

        private static Guid? Optional(PefNode node, string key)
        {
            string text = Text(node, key);
            if (text == null)
            {
                return null;
            }

            if (!System.Guid.TryParse(text, out Guid id))
            {
                throw Refuse("the key '" + key + "' holds '" + text + "', which is not a GUID.");
            }

            return id;
        }

        private static int Integer(PefNode node, string key)
        {
            if (!node.TryGet(key, out PefNode value) || value.Kind != PefNodeKind.Integer)
            {
                throw Refuse("the key '" + key + "' is missing or not an integer.");
            }

            return (int)value.AsInteger;
        }

        private static InvalidDataException Refuse(string detail)
        {
            return new InvalidDataException("The fragment is refused: " + detail);
        }

        private static readonly FieldInfo MetadataValuesField = typeof(Metadata).GetField("values", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>
        /// The drawer metadata of the entities of the tree (plan W45b): a metadata object of the entity's data, by member, attribute and value.
        /// A value of a type the fragment cannot hold refuses the write, so the caller falls back to the serializer.
        /// </summary>
        private static PefNode MetadataNodes(IProcess wrapper, HashSet<Guid> inTree)
        {
            if (MetadataValuesField == null)
            {
                throw new InvalidOperationException("The metadata of entities cannot be read (internal error).");
            }

            PefNode list = PefNode.Sequence();
            foreach (IEntity entity in PefProcessMapper.Shared.Walk(wrapper).Where(entity => inTree.Contains(entity.Id)))
            {
                PropertyInfo property = MetadataProperty(entity);
                if (property == null || !(property.GetValue(((IDataOwner)entity).Data) is Metadata metadata))
                {
                    continue;
                }

                PefNode members = PefNode.Sequence();
                foreach (KeyValuePair<string, Dictionary<string, object>> member in ValuesOf(metadata))
                {
                    PefNode attributes = PefNode.Sequence();
                    foreach (KeyValuePair<string, object> attribute in member.Value)
                    {
                        PefNode node = PefNode.Mapping();
                        node.Add("name", PefNode.Text(attribute.Key));
                        AddValue(node, attribute.Value);
                        attributes.Add(node);
                    }

                    PefNode memberNode = PefNode.Mapping();
                    memberNode.Add("name", PefNode.Text(member.Key));
                    memberNode.Add("attributes", attributes);
                    members.Add(memberNode);
                }

                PefNode entry = PefNode.Mapping();
                entry.Add("id", PefNode.Text(GuidText(entity.Id)));
                entry.Add("members", members);
                list.Add(entry);
            }

            return list;
        }

        private static void AddValue(PefNode node, object value)
        {
            switch (value)
            {
                case null:
                    node.Add("type", PefNode.Text("null"));
                    break;
                case string text:
                    node.Add("type", PefNode.Text("string"));
                    node.Add("value", PefNode.Text(text));
                    break;
                case bool flag:
                    node.Add("type", PefNode.Text("bool"));
                    node.Add("value", PefNode.Bool(flag));
                    break;
                case int integer:
                    node.Add("type", PefNode.Text("int"));
                    node.Add("value", PefNode.Integer(integer));
                    break;
                case long integer64:
                    node.Add("type", PefNode.Text("long"));
                    node.Add("value", PefNode.Integer(integer64));
                    break;
                case float single when float.IsFinite(single):
                    node.Add("type", PefNode.Text("float"));
                    node.Add("value", PefNode.Float(single));
                    break;
                case double real when double.IsFinite(real):
                    node.Add("type", PefNode.Text("double"));
                    node.Add("value", PefNode.Float(real));
                    break;
                default:
                    throw new PefFragmentNotExpressibleException("A metadata value of type '" + value.GetType().FullName + "' cannot be written in a fragment.");
            }
        }

        private static object ValueOf(PefNode node)
        {
            string type = Text(node, "type", true);
            if (type == "null")
            {
                return null;
            }

            if (!node.TryGet("value", out PefNode value))
            {
                throw Refuse("the metadata value of type '" + type + "' is missing.");
            }

            switch (type)
            {
                case "string" when value.Kind == PefNodeKind.Text:
                    return value.AsText;
                case "bool" when value.Kind == PefNodeKind.Boolean:
                    return value.AsBool;
                case "int" when value.Kind == PefNodeKind.Integer:
                    return (int)value.AsInteger;
                case "long" when value.Kind == PefNodeKind.Integer:
                    return value.AsInteger;
                case "float" when value.Kind == PefNodeKind.Float || value.Kind == PefNodeKind.Integer:
                    return (float)(value.Kind == PefNodeKind.Float ? value.AsFloat : value.AsInteger);
                case "double" when value.Kind == PefNodeKind.Float || value.Kind == PefNodeKind.Integer:
                    return value.Kind == PefNodeKind.Float ? value.AsFloat : (double)value.AsInteger;
                default:
                    throw Refuse("the metadata value of type '" + type + "' has the wrong kind.");
            }
        }

        private static void RestoreMetadata(PefNode document, Dictionary<Guid, IEntity> index)
        {
            foreach (PefNode entry in Items(document, "metadata"))
            {
                Guid id = GuidOf(entry, "id", true);
                if (!index.TryGetValue(id, out IEntity entity))
                {
                    throw Refuse("a metadata entry names " + GuidText(id) + ", which is not in the fragment.");
                }

                PropertyInfo property = MetadataProperty(entity);
                if (property == null)
                {
                    throw Refuse("the entity " + GuidText(id) + " has no metadata to restore.");
                }

                Dictionary<string, Dictionary<string, object>> values = new Dictionary<string, Dictionary<string, object>>();
                foreach (PefNode member in Items(entry, "members"))
                {
                    Dictionary<string, object> attributes = new Dictionary<string, object>();
                    foreach (PefNode attribute in Items(member, "attributes"))
                    {
                        attributes[Text(attribute, "name", true)] = ValueOf(attribute);
                    }

                    values[Text(member, "name", true)] = attributes;
                }

                Metadata metadata = new Metadata();
                MetadataValuesField.SetValue(metadata, values);
                property.SetValue(((IDataOwner)entity).Data, metadata);
            }
        }

        private static Dictionary<string, Dictionary<string, object>> ValuesOf(Metadata metadata)
        {
            if (!(MetadataValuesField.GetValue(metadata) is Dictionary<string, Dictionary<string, object>> values))
            {
                throw new PefFragmentNotExpressibleException("The metadata of an entity holds no values to write.");
            }

            return values;
        }

        /// <summary>
        /// The property of an entity's data that holds its drawer metadata, or null when the data has none.
        /// </summary>
        private static PropertyInfo MetadataProperty(IEntity entity)
        {
            if (!(entity is IDataOwner owner) || owner.Data == null)
            {
                return null;
            }

            PropertyInfo property = owner.Data.GetType().GetProperty("Metadata", BindingFlags.Public | BindingFlags.Instance);
            return property != null && property.PropertyType == typeof(Metadata) && property.CanWrite && property.CanRead ? property : null;
        }
        #endregion
    }

    /// <summary>
    /// Resources of a fragment: a Resources key is written as its own project path, so the key survives the write and the read without a project.
    /// </summary>
    internal sealed class PefFragmentResources : IPefResourceLocator
    {
        private const string Folder = "Resources/";
        private const string Extension = ".res";
        private const string Mime = "application/octet-stream";

        public static PefFragmentResources Instance { get; } = new PefFragmentResources();

        public bool TryLocate(string resourcesKey, out string mime, out string projectPath)
        {
            mime = Mime;
            projectPath = Folder + resourcesKey + Extension;
            return !string.IsNullOrEmpty(resourcesKey);
        }

        public bool TryResolveKey(string projectPath, out string resourcesKey)
        {
            if (projectPath != null && projectPath.StartsWith(Folder, StringComparison.Ordinal) && projectPath.EndsWith(Extension, StringComparison.Ordinal)
                && projectPath.Length > Folder.Length + Extension.Length)
            {
                resourcesKey = projectPath.Substring(Folder.Length, projectPath.Length - Folder.Length - Extension.Length);
                return true;
            }

            resourcesKey = null;
            return false;
        }
    }

    /// <summary>
    /// A value the fragment cannot hold. The clone falls back to the serializer.
    /// </summary>
    internal sealed class PefFragmentNotExpressibleException : Exception
    {
        public PefFragmentNotExpressibleException(string message) : base(message)
        {
        }
    }
}
