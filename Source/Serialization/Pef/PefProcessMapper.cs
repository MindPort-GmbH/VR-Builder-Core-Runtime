using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Cloning;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.RestrictiveEnvironment;
using VRBuilder.Core.SceneObjects;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The result of exporting a process: the pef document, the form record to keep for the next save (plan 13.3), and the messages of links
    /// that were left out and of lossy values.
    /// </summary>
    internal sealed class PefMappingExport
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        public PefMappingExport(PefDocument document, PefFormRecord form, IReadOnlyList<PefMessage> messages)
        {
            Document = document;
            Form = form;
            Messages = messages;
        }

        /// <summary>
        /// The document, ready for <see cref="PefProcessWriter"/>.
        /// </summary>
        public PefDocument Document { get; }

        /// <summary>
        /// The record to keep with the document for the next save.
        /// </summary>
        public PefFormRecord Form { get; }

        /// <summary>
        /// Messages about links that were left out and lossy values.
        /// </summary>
        public IReadOnlyList<PefMessage> Messages { get; }
    }

    /// <summary>
    /// The result of reading a document into a process: the process when every entity could be loaded (null otherwise), the form record to keep
    /// for the next save, one failure per entity that could not be loaded, and one placeholder message per behaviour or condition that was kept
    /// as a <see cref="FallbackBehavior"/> or <see cref="FallbackCondition"/> (plan 11.2, W31a). A placeholder is not a failure.
    /// </summary>
    internal sealed class PefMappingImport
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        public PefMappingImport(IProcess process, PefFormRecord form, IReadOnlyList<PefMessage> failures, IReadOnlyList<PefMessage> placeholders,
            IReadOnlyList<PefMessage> messages = null)
        {
            Process = process;
            Form = form;
            Failures = failures;
            Placeholders = placeholders ?? new List<PefMessage>().AsReadOnly();
            Messages = messages ?? new List<PefMessage>().AsReadOnly();
        }

        /// <summary>
        /// Messages of the import that do not stop it, such as a value that was left out or a resource that was kept (W39, W52). The caller
        /// shows them to the author.
        /// </summary>
        public IReadOnlyList<PefMessage> Messages { get; }

        /// <summary>
        /// The process, or null when <see cref="Failures"/> is not empty.
        /// </summary>
        public IProcess Process { get; }

        /// <summary>
        /// The record to keep for the next save.
        /// </summary>
        public PefFormRecord Form { get; }

        /// <summary>
        /// One failure per entity that could not be loaded. Each names the entity, its type key or member, and the code.
        /// </summary>
        public IReadOnlyList<PefMessage> Failures { get; }

        /// <summary>
        /// One message per placeholder: the entity GUID is the path, the code names why the entity was kept as a placeholder (for example
        /// <c>UnknownType</c>, <c>WrongKind</c>, <c>BadValue</c>, <c>BadChapter</c>, <c>BadChildren</c>).
        /// </summary>
        public IReadOnlyList<PefMessage> Placeholders { get; }
    }

    /// <summary>
    /// Maps a process to a pef document and back (plan task 3.4, the mapping rules of plan.md). The runtime model holds the process, the
    /// chapters, steps, transitions, behaviours and conditions with their data; the document holds the same tree with pef's names, and the
    /// form record holds what the model cannot: slugs, forms, files, the start chapter, the parameters and the unlock entries as the file has
    /// them. Both directions walk the tree with an explicit stack (plan W11).
    /// </summary>
    internal static class PefProcessMapper
    {
        /// <summary>
        /// Exports a process. Refuses the save with <see cref="MissingTypeKeyException"/> when a type has no key, and with
        /// <see cref="PefMappingException"/> when a parameter name is malformed (plan W32). Nothing is written in either case.
        /// </summary>
        /// <param name="process">The process to export.</param>
        /// <param name="registry">The registry of type keys.</param>
        /// <param name="resources">Locates the project file of a resource. Needed only when a resource occurs.</param>
        /// <param name="form">The record of the document this process was read from, or null for a new process (canonical form, plan 13.5).</param>
        /// <exception cref="ArgumentNullException">A required argument is null.</exception>
        /// <param name="externalReferences">True for a fragment (plan 6.2): a transition target outside the exported entities is written as its GUID.</param>
        public static PefMappingExport ToDocument(IProcess process, ProcessTypeRegistry registry, IPefResourceLocator resources, PefFormRecord form,
            bool externalReferences = false)
        {
            if (process == null)
            {
                throw new ArgumentNullException(nameof(process));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            return new Exporter(registry, resources, form, externalReferences).Export(process);
        }

        /// <summary>
        /// Reads a document into a process. A behaviour or condition whose type key is unknown, or whose data its type cannot hold, is kept as a
        /// placeholder and reported in <see cref="PefMappingImport.Placeholders"/> (plan 11.2, B3, B6, B7, R16). Every other entity that cannot be
        /// loaded is reported in <see cref="PefMappingImport.Failures"/>, and then there is no process. Unlock entries whose property types are
        /// unknown are kept in the record and written back (plan 10.4).
        /// </summary>
        /// <param name="document">The document, as the reader returns it.</param>
        /// <param name="form">The record the reader returned with it, or null.</param>
        /// <param name="registry">The registry of type keys.</param>
        /// <param name="resources">Locates the Resources key of a project file. Needed only when a resource occurs.</param>
        /// <param name="isGroup">Tells whether a GUID of an unlock entry is a group (<c>GroupsToUnlock</c>) rather than a single object (plan Unlock:
        /// the scene's groups are not known to the mapper). Null means: an entry without property types is a group, the others are objects.</param>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="registry"/> is null.</exception>
        public static PefMappingImport ToProcess(
            PefDocument document,
            PefFormRecord form,
            ProcessTypeRegistry registry,
            IPefResourceLocator resources,
            Func<Guid, bool> isGroup = null,
            bool externalReferences = false)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            // A data failure of a known type (B3, B6, B7) is found while the process is wired. The import then runs again with that entity as a
            // placeholder, so the result is always built from one consistent pass. Each run makes the set of forced entities grow, so it ends.
            var forced = new Dictionary<Guid, Importer.Problem>();
            while (true)
            {
                var importer = new Importer(registry, resources, form, isGroup, forced, externalReferences);
                var result = importer.Import(document);
                var fresh = importer.Rejected.Where(pair => !forced.ContainsKey(pair.Key)).ToList();
                if (fresh.Count == 0)
                {
                    return result;
                }

                foreach (var pair in fresh)
                {
                    forced.Add(pair.Key, pair.Value);
                }
            }
        }

        /// <summary>
        /// Helpers shared by both directions.
        /// </summary>
        internal static class Shared
        {
            /// <summary>
            /// The placeholder reason for a key the registry does not answer. A key that a tolerant registry left out names the problem and the other
            /// holders of a duplicate (plan W48c); any other key is simply unknown.
            /// </summary>
            public static string UnknownKeyReason(ProcessTypeRegistry registry, string key)
            {
                var problems = registry.ProblemsOfKey(key);
                if (problems.Count == 0)
                {
                    return "the key is not a type key the registry knows.";
                }

                return "the registry left the key out (" + string.Join("; ", problems.Select(problem => problem.Kind + ": " + problem.Message)) + ").";
            }

            /// <summary>
            /// The name of an entity's data as the runtime shows it, or "" when there is none or its getter throws (plan mapping rules, Name).
            /// </summary>
            public static string NameOf(object data)
            {
                var property = data?.GetType().GetProperty("Name");
                if (property == null || property.GetGetMethod(true) == null)
                {
                    return "";
                }

                try
                {
                    return property.GetValue(data) as string ?? "";
                }
                catch (Exception)
                {
                    return "";
                }
            }

            /// <summary>
            /// Sets the name of an entity's data when the runtime allows it.
            /// </summary>
            public static void SetName(object data, string name)
            {
                var property = data?.GetType().GetProperty("Name");
                if (property != null && property.CanWrite && property.GetSetMethod(true) != null)
                {
                    property.SetValue(data, name);
                }
            }

            /// <summary>
            /// The child entities of a data object (its collection children), without nulls, in order.
            /// </summary>
            public static List<IEntity> ChildrenOf(object data)
            {
                if (data is IEntityCollectionData collection)
                {
                    return collection.GetChildren().Where(child => child != null).ToList();
                }

                return new List<IEntity>();
            }

            /// <summary>
            /// Gives an entity the GUID it has in the file.
            /// </summary>
            public static void Restore(IEntity entity, Guid id)
            {
                ((IRestorableEntity)entity).RestoreId(id);
            }

            /// <summary>
            /// Creates an instance of an entity or data type the way the V4 serializer does (plan W29: what V4 loads, V5 loads). A parameterless
            /// constructor is used when there is one. Otherwise a constructor marked <c>[JsonConstructor]</c> is used, or else the constructor with
            /// the fewest parameters; each parameter gets its default value, or null and the default of a value type. Some types (for example
            /// <c>RandomlySelectedCondition</c> in VR Builder Pro) have no parameterless constructor.
            /// </summary>
            /// <exception cref="MissingMethodException">The type has no constructor at all.</exception>
            /// <exception cref="TargetInvocationException">The constructor threw.</exception>
            public static object CreateInstance(Type type)
            {
                var parameterless = type.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (parameterless != null)
                {
                    return parameterless.Invoke(null);
                }

                var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .OrderBy(constructor => constructor.GetParameters().Length)
                    .ToList();
                var chosen = constructors.FirstOrDefault(constructor => constructor.GetCustomAttributes(true)
                        .Any(attribute => attribute.GetType().Name == "JsonConstructorAttribute"))
                    ?? constructors.FirstOrDefault();
                if (chosen == null)
                {
                    throw new MissingMethodException(type.FullName, ".ctor");
                }

                var arguments = chosen.GetParameters()
                    .Select(parameter => parameter.HasDefaultValue
                        ? parameter.DefaultValue
                        : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                    .ToArray();
                return chosen.Invoke(arguments);
            }

            /// <summary>
            /// The element type of a list type, or object.
            /// </summary>
            public static Type ElementType(Type listType)
            {
                return listType.GetInterfaces()
                    .Concat(new[] { listType })
                    .Where(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                    .Select(candidate => candidate.GetGenericArguments()[0])
                    .FirstOrDefault() ?? typeof(object);
            }

            /// <summary>
            /// The pef key of a type, or null when it has none.
            /// </summary>
            public static string KeyOf(ProcessTypeRegistry registry, Type type)
            {
                return registry.TryGetKey(type, out var key) ? key : null;
            }

            /// <summary>
            /// Every process entity of the tree in tree order (process, chapters, steps, transitions, behaviours and conditions, with
            /// sub-chapters). Iterative (plan W11).
            /// </summary>
            public static IEnumerable<IEntity> Walk(IProcess process)
            {
                // Each entity has exactly one owner (spec 4.2). Every entity is recorded with its owner the first time it is pushed; an entity that
                // is pushed again is either the ring of its own ancestors (a cycle) or a second owner. Both refuse the save by name, so the walk
                // always ends (plan W11, spec 8.2) instead of looping.
                var owners = new Dictionary<object, object>(new IdentityComparer());
                var stack = new Stack<IEntity>();
                owners.Add(process, null);
                stack.Push(process);
                while (stack.Count > 0)
                {
                    var entity = stack.Pop();
                    yield return entity;

                    var children = new List<IEntity>();
                    switch (entity)
                    {
                        case IProcess p:
                            children.AddRange(p.Data.Chapters.Where(chapter => chapter != null));
                            break;
                        case IChapter c:
                            children.AddRange(c.Data.Steps.Where(step => step != null));
                            break;
                        case IStep s:
                            children.AddRange(s.Data.Behaviors.Data.Behaviors.Where(behavior => behavior != null));
                            children.AddRange(s.Data.Transitions.Data.Transitions.Where(transition => transition != null));
                            break;
                        case ITransition t:
                            children.AddRange(t.Data.Conditions.Where(condition => condition != null));
                            break;
                        case IBehavior b:
                            children.AddRange(ChildrenOf(((IDataOwner)b).Data));
                            break;
                    }

                    foreach (var child in children)
                    {
                        if (owners.ContainsKey(child))
                        {
                            throw ContainmentError(child, entity, owners);
                        }

                        owners.Add(child, entity);
                    }

                    for (var i = children.Count - 1; i >= 0; i--)
                    {
                        stack.Push(children[i]);
                    }
                }
            }
        }

        /// <summary>
        /// The refusal of a child that already has an owner: a containment cycle when the child is one of the owner's ancestors (the ring is named),
        /// else an entity with two owners (both are named). Nothing is written, and the walk stops.
        /// </summary>
        private static PefMappingException ContainmentError(IEntity child, IEntity owner, Dictionary<object, object> owners)
        {
            var chain = new List<object>();
            for (object current = owner; current != null; current = owners[current])
            {
                chain.Add(current);
            }

            chain.Reverse();
            var ring = -1;
            for (var i = 0; i < chain.Count; i++)
            {
                if (ReferenceEquals(chain[i], child))
                {
                    ring = i;
                }
            }

            if (ring >= 0)
            {
                var names = chain.Skip(ring).Concat(new object[] { child }).Select(entity => DescribeEntity((IEntity)entity));
                return new PefMappingException(
                    PefMappingErrorKind.ContainmentCycle,
                    "containment",
                    "is a cycle: " + string.Join(" -> ", names) + ". An entity must not be its own ancestor (spec 4.2, 8.2).");
            }

            return new PefMappingException(
                PefMappingErrorKind.SharedEntity,
                "containment",
                DescribeEntity(child) + " is contained twice, under " + DescribeEntity((IEntity)owners[child]) + " and under "
                + DescribeEntity(owner) + ". Each entity has exactly one owner (spec 4.2).");
        }

        private static string DescribeEntity(IEntity entity)
        {
            var kind = entity is IProcess ? "process"
                : entity is IChapter ? "chapter"
                : entity is IStep ? "step"
                : entity is ITransition ? "transition"
                : entity is IBehavior ? "behaviour"
                : "condition";
            return kind + " " + entity.Id.ToString("D");
        }

        /// <summary>
        /// Compares by identity, so that two equal-looking objects are two values.
        /// </summary>
        private sealed class IdentityComparer : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            }
        }

        private static PefValueContext NewContext(ProcessTypeRegistry registry, IPefResourceLocator resources, IPefEntityLookup lookup)
        {
            return new PefValueContext(
                PefValueConverters.Standard(PefRuntimeValueConverters.All()),
                registry,
                new PefParameterObjectMapper(),
                lookup,
                resources);
        }

        /// <summary>
        /// A node of the tree still to be built, and the attachment of the built node to its parent. The stack keeps the walk iterative.
        /// </summary>
        private sealed class Pending
        {
            public Pending(IEntity source, Action<PefEntity> attach)
            {
                Source = source;
                Attach = attach;
            }

            public IEntity Source { get; }

            public Action<PefEntity> Attach { get; }
        }

        /// <summary>
        /// The export of a process (plan "Mapping rules": Identity, Links, Step, Params, Children, Name, Values, Refused save).
        /// </summary>
        private sealed class Exporter
        {
            private readonly ProcessTypeRegistry registry;
            private readonly PefValueContext context;
            private readonly PefFormRecord record;
            private readonly bool isNew;
            private readonly List<PefMessage> messages = new List<PefMessage>();
            private readonly HashSet<Guid> chapterIds = new HashSet<Guid>();
            private readonly HashSet<Guid> stepIds = new HashSet<Guid>();
            private readonly bool externalReferences;

            public Exporter(ProcessTypeRegistry registry, IPefResourceLocator resources, PefFormRecord form, bool externalReferences = false)
            {
                this.registry = registry;
                this.externalReferences = externalReferences;
                context = NewContext(registry, resources, null);
                isNew = form == null;
                record = form == null ? new PefFormRecord() : form.Clone();
            }

            public PefMappingExport Export(IProcess process)
            {
                var keyless = new HashSet<Type>();
                foreach (var chapter in process.Data.Chapters.Where(item => item != null))
                {
                    chapterIds.Add(chapter.Id);
                }

                foreach (var entity in Shared.Walk(process).ToList())
                {
                    switch (entity)
                    {
                        case IStep step:
                            stepIds.Add(step.Id);
                            if (((IDataOwner)step).Data is ILockableStepData lockable)
                            {
                                CollectUnlockTypes(lockable, keyless);
                            }

                            break;
                        case IBehavior behavior:
                            // A placeholder carries the key of its file, and its parameters are plain nodes (no types to key).
                            if (behavior is FallbackBehavior)
                            {
                                break;
                            }

                            CheckKey(behavior.GetType(), keyless);
                            CollectValues(((IDataOwner)behavior).Data, keyless);
                            break;
                        case ICondition condition:
                            if (condition is FallbackCondition)
                            {
                                break;
                            }

                            CheckKey(condition.GetType(), keyless);
                            CollectValues(((IDataOwner)condition).Data, keyless);
                            break;
                    }
                }

                if (keyless.Count > 0)
                {
                    throw MissingKey(registry, keyless);
                }

                var document = new PefDocument { Process = BuildProcess(process) };
                messages.AddRange(context.Messages);

                var present = new HashSet<Guid>(document.EnumerateTreeOrder().Select(entity => entity.Guid));
                foreach (var stale in record.RecordedGuids.Where(guid => !present.Contains(guid)).ToList())
                {
                    record.Remove(stale);
                }

                return new PefMappingExport(document, record, messages.AsReadOnly());
            }

            private void CheckKey(Type type, HashSet<Type> keyless)
            {
                if (!registry.TryGetKey(type, out _))
                {
                    keyless.Add(type);
                }
            }

            /// <summary>
            /// Collects the types of values that need a key: abstract or interface declared values whose runtime type has none, and the types
            /// inside them. Iterative. Entity values are not values of this kind (they are entities).
            /// </summary>
            private void CollectValues(object data, HashSet<Type> keyless)
            {
                if (data == null)
                {
                    return;
                }

                var visited = new HashSet<object>(new IdentityComparer());
                var work = new Stack<KeyValuePair<object, Type>>();
                foreach (var member in PefParameterCatalogue.Of(data.GetType()).Members)
                {
                    work.Push(new KeyValuePair<object, Type>(member.Get(data), member.ValueType));
                }

                while (work.Count > 0)
                {
                    var item = work.Pop();
                    var value = item.Key;
                    var declared = item.Value;
                    if (value == null || value is IEntity || value is string)
                    {
                        continue;
                    }

                    var type = value.GetType();
                    if ((declared.IsAbstract || declared.IsInterface) && !registry.TryGetKey(type, out _))
                    {
                        keyless.Add(type);
                    }

                    if (!visited.Add(value))
                    {
                        continue;
                    }

                    if (value is IEnumerable elements)
                    {
                        var element = Shared.ElementType(type);
                        foreach (var child in elements)
                        {
                            work.Push(new KeyValuePair<object, Type>(child, element));
                        }

                        continue;
                    }

                    foreach (var member in PefParameterCatalogue.Of(type).Members)
                    {
                        work.Push(new KeyValuePair<object, Type>(member.Get(value), member.ValueType));
                    }
                }
            }

            private void CollectUnlockTypes(ILockableStepData lockable, HashSet<Type> keyless)
            {
                foreach (var reference in lockable.ToUnlock ?? Enumerable.Empty<LockablePropertyReference>())
                {
                    var type = reference == null || string.IsNullOrEmpty(reference.Type) ? null : Type.GetType(reference.Type);
                    if (type != null)
                    {
                        CheckKey(type, keyless);
                    }
                }

                foreach (var pair in lockable.GroupsToUnlock ?? new Dictionary<Guid, IEnumerable<Type>>())
                {
                    foreach (var type in pair.Value ?? Enumerable.Empty<Type>())
                    {
                        if (type != null)
                        {
                            CheckKey(type, keyless);
                        }
                    }
                }
            }

            /// <summary>
            /// Builds the process and its whole tree. Each entity is created when it is taken from the stack and attached to its parent; its
            /// children are pushed in reverse, so they are attached in list order.
            /// </summary>
            private PefProcess BuildProcess(IProcess process)
            {
                var pef = new PefProcess(process.Id)
                {
                    Name = Shared.NameOf(process.Data),
                    LocalizationTable = NonEmpty(process.ProcessMetadata?.StringLocalizationTable)
                };

                var work = new Stack<Pending>();
                PushAll(work, process.Data.Chapters.Where(chapter => chapter != null).ToList(), node => pef.Chapters.Add((PefChapter)node));
                Drain(work);

                Guid? start = isNew
                    ? (pef.Chapters.Count > 0 ? pef.Chapters[0].Guid : (Guid?)null)
                    : record.ProcessStartChapter;

                if (start.HasValue && !chapterIds.Contains(start.Value))
                {
                    Message("Dangling", process.Id, "startChapter " + start.Value.ToString("D") + " names no chapter of process.chapters; it is left out.");
                    start = null;
                }

                pef.StartChapter = start;
                record.ProcessStartChapter = start;
                return pef;
            }

            private static void PushAll<T>(Stack<Pending> work, IReadOnlyList<T> sources, Action<PefEntity> attach) where T : IEntity
            {
                for (var i = sources.Count - 1; i >= 0; i--)
                {
                    work.Push(new Pending(sources[i], attach));
                }
            }

            private void Drain(Stack<Pending> work)
            {
                while (work.Count > 0)
                {
                    var item = work.Pop();
                    var node = CreateNode(item.Source, work);
                    item.Attach(node);
                }
            }

            /// <summary>
            /// Creates the pef node of one entity without its children, and pushes the children with their attachments.
            /// </summary>
            private PefEntity CreateNode(IEntity source, Stack<Pending> work)
            {
                switch (source)
                {
                    case IChapter chapter:
                        {
                            var pef = new PefChapter(chapter.Id) { Name = Shared.NameOf(chapter.Data) };
                            var steps = (chapter.Data.Steps ?? new List<IStep>()).Where(step => step != null).ToList();
                            var first = chapter.Data.FirstStep;
                            if (first != null)
                            {
                                if (steps.Any(step => step.Id == first.Id))
                                {
                                    pef.StartStep = first.Id;
                                }
                                else
                                {
                                    Message("Dangling", chapter.Id, "startStep " + first.Id.ToString("D") + " names no step of its chapter; it is left out.");
                                }
                            }

                            PushAll(work, steps, node => pef.Steps.Add((PefStep)node));
                            return pef;
                        }

                    case IStep step:
                        {
                            var data = step.Data;
                            var kind = step is Step concrete && concrete.StepMetadata != null ? concrete.StepMetadata.StepType : null;
                            if (kind == "default" || string.IsNullOrEmpty(kind))
                            {
                                kind = null;
                            }

                            var pef = new PefStep(step.Id)
                            {
                                Name = Shared.NameOf(data),
                                Kind = kind,
                                Description = NonEmpty(data.Description)
                            };

                            if (data is ILockableStepData lockable)
                            {
                                BuildUnlock(lockable, pef.Unlock, step.Id);
                            }

                            PushAll(work, data.Transitions.Data.Transitions.Where(transition => transition != null).ToList(), node => pef.Transitions.Add((PefTransition)node));
                            PushAll(work, data.Behaviors.Data.Behaviors.Where(behavior => behavior != null).ToList(), node => pef.Behaviors.Add((PefBehavior)node));
                            return pef;
                        }

                    case ITransition transition:
                        {
                            var pef = new PefTransition(transition.Id);
                            var reference = (transition as Transition)?.Data.TargetStepReference;
                            if (reference != null && reference.Id != Guid.Empty)
                            {
                                // A fragment (plan 6.2) keeps a target outside its own entities as a plain GUID.
                                if (stepIds.Contains(reference.Id) || externalReferences)
                                {
                                    pef.To = reference.Id;
                                }
                                else
                                {
                                    Message("Dangling", transition.Id, "to " + reference.Id.ToString("D") + " names no step of the process; it is left out.");
                                }
                            }

                            PushAll(work, transition.Data.Conditions.Where(condition => condition != null).ToList(), node => pef.Conditions.Add((PefCondition)node));
                            return pef;
                        }

                    case IBehavior behavior:
                        {
                            var data = ((IDataOwner)behavior).Data;
                            // A placeholder is written as the type it was read as, with the parameters the file has (plan 11.2).
                            var placeholder = behavior as FallbackBehavior;
                            var pef = new PefBehavior(behavior.Id)
                            {
                                Type = placeholder != null ? placeholder.TypeKey : KeyFor(behavior.GetType()),
                                Name = Shared.NameOf(data),
                                Params = placeholder != null ? PefNodeCopy.Clone(placeholder.Parameters) : BuildParams(data, behavior.Id, behavior.GetType())
                            };

                            var children = Shared.ChildrenOf(data);
                            PushAll(work, children.OfType<IBehavior>().ToList(), node => pef.Behaviors.Add((PefBehavior)node));
                            PushAll(work, children.OfType<IChapter>().ToList(), node => pef.Chapters.Add((PefChapter)node));
                            return pef;
                        }

                    case ICondition condition:
                        {
                            var data = ((IDataOwner)condition).Data;
                            var placeholder = condition as FallbackCondition;
                            return new PefCondition(condition.Id)
                            {
                                Type = placeholder != null ? placeholder.TypeKey : KeyFor(condition.GetType()),
                                Name = Shared.NameOf(data),
                                Params = placeholder != null ? PefNodeCopy.Clone(placeholder.Parameters) : BuildParams(data, condition.Id, condition.GetType())
                            };
                        }
                }

                throw new InvalidOperationException("The entity " + source.GetType().Name + " is not known to the mapper.");
            }

            /// <summary>
            /// The unlock entries of a step (plan 10.4, R14). The model gives one entry per object with its property types, and one entry per
            /// group. When the step has a record of the entries the file had or the last save wrote, and the model still holds the same
            /// objects, properties and groups, the record is written back unchanged (order, groups, unknown keys and duplicates kept). Otherwise
            /// the model's entries are written, duplicates merged, and the recorded entries with unknown keys follow them.
            /// </summary>
            private void BuildUnlock(ILockableStepData lockable, List<PefUnlockEntry> entries, Guid owner)
            {
                var modelEntries = ModelUnlock(lockable, owner, out var modelPairs, out var modelGroups);

                if (!record.TryGetUnlock(owner, out var rawEntries, out _))
                {
                    entries.AddRange(modelEntries);
                }
                else
                {
                    var rawGroups = RawGroups(rawEntries, record, owner, out var rawPairs);
                    if (SameSemantics(modelPairs, rawPairs) && SameSemantics(modelGroups, rawGroups))
                    {
                        entries.AddRange(rawEntries);
                    }
                    else
                    {
                        AttachUnknownKeys(modelEntries, rawEntries, entries);
                    }
                }

                record.SetUnlock(owner, entries, modelGroups.Keys);
            }

            private List<PefUnlockEntry> ModelUnlock(
                ILockableStepData lockable,
                Guid owner,
                out Dictionary<Guid, HashSet<string>> pairs,
                out Dictionary<Guid, HashSet<string>> groups)
            {
                pairs = new Dictionary<Guid, HashSet<string>>();
                groups = new Dictionary<Guid, HashSet<string>>();
                var entries = new List<PefUnlockEntry>();
                var byObject = new Dictionary<Guid, PefUnlockEntry>();

                foreach (var reference in lockable.ToUnlock ?? Enumerable.Empty<LockablePropertyReference>())
                {
                    if (reference == null)
                    {
                        continue;
                    }

                    var key = PropertyKey(reference.Type, owner);
                    if (key == null)
                    {
                        continue;
                    }

                    foreach (var objectId in ObjectGuids(reference.TargetObject))
                    {
                        if (!byObject.TryGetValue(objectId, out var entry))
                        {
                            entry = new PefUnlockEntry();
                            entry.Objects.Add(objectId.ToString("D"));
                            byObject.Add(objectId, entry);
                            entries.Add(entry);
                        }

                        if (!entry.Properties.Contains(key))
                        {
                            entry.Properties.Add(key);
                        }

                        if (!pairs.TryGetValue(objectId, out var keys))
                        {
                            pairs[objectId] = keys = new HashSet<string>(StringComparer.Ordinal);
                        }

                        keys.Add(key);
                    }
                }

                foreach (var pair in lockable.GroupsToUnlock ?? new Dictionary<Guid, IEnumerable<Type>>())
                {
                    var entry = new PefUnlockEntry();
                    entry.Objects.Add(pair.Key.ToString("D"));
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var type in pair.Value ?? Enumerable.Empty<Type>())
                    {
                        var key = type == null ? null : Shared.KeyOf(registry, type);
                        if (key != null && keys.Add(key))
                        {
                            entry.Properties.Add(key);
                        }
                    }

                    groups[pair.Key] = keys;
                    entries.Add(entry);
                }

                return entries;
            }

            /// <summary>
            /// The semantics of recorded entries, read as the import reads them: a known property key of an object is a pair, and the keys of
            /// a group (an entry without properties, or an object the record classifies as a group) are the group's keys. Unknown keys hold
            /// nothing.
            /// </summary>
            private Dictionary<Guid, HashSet<string>> RawGroups(
                List<PefUnlockEntry> entries,
                PefFormRecord recorded,
                Guid owner,
                out Dictionary<Guid, HashSet<string>> pairs)
            {
                recorded.TryGetUnlock(owner, out _, out var groupGuids);
                pairs = new Dictionary<Guid, HashSet<string>>();
                var groups = new Dictionary<Guid, HashSet<string>>();
                foreach (var entry in entries)
                {
                    foreach (var text in entry.Objects)
                    {
                        if (!Guid.TryParse(text, out var objectId))
                        {
                            continue;
                        }

                        var isGroup = entry.Properties.Count == 0 || groupGuids.Contains(objectId);
                        if (isGroup && !groups.ContainsKey(objectId))
                        {
                            groups[objectId] = new HashSet<string>(StringComparer.Ordinal);
                        }

                        foreach (var key in entry.Properties)
                        {
                            if (!registry.TryGetType(key, out _))
                            {
                                continue;
                            }

                            var target = isGroup ? groups : pairs;
                            if (!target.TryGetValue(objectId, out var keys))
                            {
                                target[objectId] = keys = new HashSet<string>(StringComparer.Ordinal);
                            }

                            keys.Add(key);
                        }
                    }
                }

                return groups;
            }

            /// <summary>
            /// Writes the model's entries, and attaches the unknown property keys of the recorded entries to the object they belong to (plan 10.4,
            /// W11): to the model's entry of that object when there is one, else to a new entry of the object alone. The known pairs come only from
            /// the model, so a removed pair does not come back, and an object with an unknown key is written once.
            /// </summary>
            private void AttachUnknownKeys(List<PefUnlockEntry> modelEntries, List<PefUnlockEntry> rawEntries, List<PefUnlockEntry> entries)
            {
                var unknownByObject = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                var objectOrder = new List<string>();
                foreach (var raw in rawEntries)
                {
                    foreach (var text in raw.Objects)
                    {
                        if (!Guid.TryParse(text, out var objectId))
                        {
                            continue;
                        }

                        var objectText = objectId.ToString("D");
                        foreach (var key in raw.Properties.Where(key => !registry.TryGetType(key, out _)))
                        {
                            if (!unknownByObject.TryGetValue(objectText, out var keys))
                            {
                                unknownByObject[objectText] = keys = new List<string>();
                                objectOrder.Add(objectText);
                            }

                            if (!keys.Contains(key))
                            {
                                keys.Add(key);
                            }
                        }
                    }
                }

                entries.AddRange(modelEntries);
                foreach (var objectText in objectOrder)
                {
                    var entry = modelEntries.FirstOrDefault(candidate => candidate.Objects.Count == 1 && candidate.Objects[0] == objectText);
                    if (entry == null)
                    {
                        entry = new PefUnlockEntry();
                        entry.Objects.Add(objectText);
                        entries.Add(entry);
                    }

                    foreach (var key in unknownByObject[objectText])
                    {
                        if (!entry.Properties.Contains(key))
                        {
                            entry.Properties.Add(key);
                        }
                    }
                }
            }

            private static bool SameSemantics(Dictionary<Guid, HashSet<string>> left, Dictionary<Guid, HashSet<string>> right)
            {
                return left.Count == right.Count
                    && left.All(pair => right.TryGetValue(pair.Key, out var keys) && pair.Value.SetEquals(keys));
            }

            private string PropertyKey(string assemblyQualifiedName, Guid owner)
            {
                var type = string.IsNullOrEmpty(assemblyQualifiedName) ? null : Type.GetType(assemblyQualifiedName);
                if (type == null)
                {
                    Message("UnsupportedValue", owner, "the lockable property type " + (assemblyQualifiedName ?? "(none)") + " cannot be found; its unlock entry is left out.");
                    return null;
                }

                return Shared.KeyOf(registry, type);
            }

            private List<Guid> ObjectGuids(SingleSceneObjectReference reference)
            {
                var guids = new List<Guid>();
                if (reference == null)
                {
                    return guids;
                }

                var node = context.ToNode(reference, typeof(SingleSceneObjectReference), "unlock");
                if (node == null)
                {
                    return guids;
                }

                if (node.Kind == PefNodeKind.Text && Guid.TryParse(node.AsText, out var single))
                {
                    guids.Add(single);
                }
                else if (node.Kind == PefNodeKind.Sequence)
                {
                    foreach (var item in node.Items)
                    {
                        if (Guid.TryParse(item.AsText, out var guid))
                        {
                            guids.Add(guid);
                        }
                    }
                }

                return guids;
            }

            /// <summary>
            /// The parameters of a behaviour or condition (plan "Params"): the parameter order and the unknown keys of the file are kept (form
            /// record); a parameter absent from the file stays absent while its value equals the value a new instance of the owner type
            /// has (the value an absent key reads as); a new entity writes every parameter the model holds. Null values are left out.
            /// </summary>
            private PefNode BuildParams(object data, Guid guid, Type ownerType)
            {
                var set = PefParameterCatalogue.Of(data.GetType());
                set.ThrowIfMalformed();

                var current = CurrentValues(data, set, guid);
                PefMemberValues.ReportSkipped(set, data, guid.ToString("D"), context);
                var result = PefNode.Mapping();

                if (!record.TryGetParameters(guid, out var kept))
                {
                    foreach (var member in set.Members)
                    {
                        if (current.TryGetValue(member.Name, out var node))
                        {
                            result.Add(member.Name, node);
                        }
                    }
                }
                else
                {
                    var defaults = DefaultValues(ownerType, set, guid);
                    for (var i = 0; i < kept.Count; i++)
                    {
                        var key = kept.Keys[i];
                        if (set.TryFind(key, out _))
                        {
                            if (current.TryGetValue(key, out var node))
                            {
                                result.Add(key, node);
                            }
                        }
                        else
                        {
                            result.Add(key, PefNodeCopy.Clone(kept.ValueAt(i)));
                        }
                    }

                    foreach (var member in set.Members)
                    {
                        if (kept.TryGet(member.Name, out _) || !current.TryGetValue(member.Name, out var node))
                        {
                            continue;
                        }

                        if (defaults.TryGetValue(member.Name, out var fallback) && PefNode.DeepEquals(node, fallback))
                        {
                            continue;
                        }

                        result.Add(member.Name, node);
                    }
                }

                record.SetParameters(guid, result);
                return result;
            }

            private Dictionary<string, PefNode> CurrentValues(object data, PefParameterSet set, Guid guid)
            {
                var values = new Dictionary<string, PefNode>(StringComparer.Ordinal);
                foreach (var member in set.Members)
                {
                    var value = member.Get(data);
                    var node = ConvertMember(member, data, value, guid);
                    if (node != null)
                    {
                        values[member.Name] = node;
                    }
                }

                return values;
            }

            /// <summary>
            /// The values an absent key reads as: a new instance of the owner type, created the way the import creates one (its constructor).
            /// </summary>
            private Dictionary<string, PefNode> DefaultValues(Type ownerType, PefParameterSet set, Guid guid)
            {
                try
                {
                    if (Shared.CreateInstance(ownerType) is IDataOwner fresh)
                    {
                        return CurrentValues(fresh.Data, set, guid);
                    }
                }
                catch (Exception exception) when (exception is MissingMethodException || exception is TargetInvocationException)
                {
                }

                return new Dictionary<string, PefNode>(StringComparer.Ordinal);
            }

            private PefNode ConvertMember(PefParameterMember member, object owner, object value, Guid guid)
            {
                try
                {
                    return PefMemberValues.ToNode(member, owner, value, guid.ToString("D") + "/" + member.Name, context);
                }
                catch (PefValueException exception) when (exception.Kind == PefValueErrorKind.NotFinite)
                {
                    throw new PefWriteException(
                        PefWriteErrorKind.NotFinite,
                        member.Member + " holds a value that is not finite (" + exception.Detail + ").");
                }
                catch (PefValueException exception)
                {
                    throw new PefMappingException(PefMappingErrorKind.UnsupportedValue, member.Member, "cannot be written: " + exception.Detail);
                }
            }

            private string KeyFor(Type type)
            {
                if (!registry.TryGetKey(type, out var key))
                {
                    throw MissingKey(registry, new[] { type });
                }

                return key;
            }

            /// <summary>
            /// The refusal for types without a usable key. The problems a tolerant registry left out for them are attached, so the message names
            /// why each type has no key (plan W47).
            /// </summary>
            internal static MissingTypeKeyException MissingKey(ProcessTypeRegistry registry, IEnumerable<Type> types)
            {
                var refused = types.Distinct().ToList();
                var problems = refused.SelectMany(type => registry.ProblemsOf(type)).Distinct().ToList();
                return new MissingTypeKeyException(refused, problems);
            }

            private void Message(string code, Guid entity, string text)
            {
                messages.Add(new PefMessage(code, text, null, entity.ToString("D")));
            }

            private static string NonEmpty(string text)
            {
                return string.IsNullOrEmpty(text) ? null : text;
            }
        }

        /// <summary>
        /// The import of a document (plan "Mapping rules" in reverse: Identity, Links, Step, Unlock, Params, Children, Values). The objects are
        /// created first, then wired, then their parameters are read, so that an entity reference finds its target whatever its place. One run
        /// builds one process. A known entity whose data its type cannot hold (plan B3, B6, B7) is rejected in the run; the caller then runs
        /// again with that entity forced to be a placeholder (see <see cref="PefProcessMapper.ToProcess"/>).
        /// </summary>
        private sealed class Importer
        {
            private readonly ProcessTypeRegistry registry;
            private readonly IPefResourceLocator resources;
            private readonly PefFormRecord record;
            private readonly Func<Guid, bool> isGroup;
            private readonly Dictionary<Guid, Problem> forced;
            private readonly List<PefMessage> failures = new List<PefMessage>();
            private readonly List<PefMessage> placeholders = new List<PefMessage>();
            private readonly Dictionary<Guid, Problem> rejected = new Dictionary<Guid, Problem>();
            private readonly Dictionary<Guid, IEntity> entities = new Dictionary<Guid, IEntity>();
            private readonly Dictionary<PefEntity, object> created = new Dictionary<PefEntity, object>();
            // A fragment (plan 6.2) may name entities outside its own tree: such targets are kept as plain GUIDs.
            private readonly bool externalReferences;
            private PefValueContext context;

            public Importer(
                ProcessTypeRegistry registry,
                IPefResourceLocator resources,
                PefFormRecord form,
                Func<Guid, bool> isGroup,
                Dictionary<Guid, Problem> forced,
                bool externalReferences = false)
            {
                this.registry = registry;
                this.resources = resources;
                this.isGroup = isGroup;
                this.forced = forced;
                this.externalReferences = externalReferences;
                record = form == null ? new PefFormRecord() : form.Clone();
            }

            /// <summary>
            /// The known entities whose data failed in this run, with the reason. Empty when the run built the process.
            /// </summary>
            public IReadOnlyDictionary<Guid, Problem> Rejected => rejected;

            /// <summary>
            /// Why an entity is kept as a placeholder: a short code and the text of the reason.
            /// </summary>
            public sealed class Problem
            {
                public Problem(string code, string detail)
                {
                    Code = code;
                    Detail = detail;
                }

                public string Code { get; }

                public string Detail { get; }
            }

            public PefMappingImport Import(PefDocument document)
            {
                if (document.Process == null)
                {
                    failures.Add(new PefMessage("NoProcess", "The document holds no process, so there is nothing to load.", null, null));
                    return new PefMappingImport(null, record, failures.AsReadOnly(), placeholders.AsReadOnly());
                }

                ReportUnplaced(document);

                var order = document.EnumerateTreeOrder().ToList();

                foreach (var entity in order)
                {
                    var instance = Create(entity);
                    if (instance == null)
                    {
                        continue;
                    }

                    created[entity] = instance;
                    if (instance is IEntity madeEntity)
                    {
                        if (entities.ContainsKey(entity.Guid))
                        {
                            Fail(entity, "DuplicateEntity", "the GUID is already loaded; the second entity is not loaded.");
                            continue;
                        }

                        entities.Add(entity.Guid, madeEntity);
                    }
                }

                context = NewContext(registry, resources, new PefEntityLookup(entities));

                foreach (var entity in order)
                {
                    Wire(entity);
                }

                foreach (var entity in order)
                {
                    if (entity is PefBehavior || entity is PefCondition)
                    {
                        ApplyParameters(entity);
                    }
                }

                foreach (var behavior in order.OfType<PefBehavior>())
                {
                    CheckOwnedChapters(behavior);
                }

                record.ProcessStartChapter = document.Process.StartChapter;

                // Decided once, at load (plan W41a): a step learns here whether it holds a placeholder, so that activation does not search every step.
                foreach (var step in order.OfType<PefStep>())
                {
                    if (created.TryGetValue(step, out var madeStep) && madeStep is Step runtimeStep)
                    {
                        runtimeStep.HoldsPlaceholder = Step.UnknownTypeKeysOf(runtimeStep.Data).Count > 0;
                    }
                }

                var process = failures.Count == 0 && rejected.Count == 0 && created.TryGetValue(document.Process, out var made) ? made as IProcess : null;
                return new PefMappingImport(process, record, failures.AsReadOnly(), placeholders.AsReadOnly(), context.Messages);
            }

            private void ReportUnplaced(PefDocument document)
            {
                var roots = new List<PefEntity>();
                roots.AddRange(document.UnplacedChapters);
                roots.AddRange(document.UnplacedSteps);
                roots.AddRange(document.UnplacedTransitions);
                roots.AddRange(document.UnplacedBehaviors);
                roots.AddRange(document.UnplacedConditions);
                foreach (var root in roots)
                {
                    Fail(root, "Unreferenced", "nothing includes this definition, so it has no place in the process.");
                }
            }

            private object Create(PefEntity entity)
            {
                switch (entity)
                {
                    case PefProcess p:
                        {
                            var process = new Process(p.Name ?? "", new List<IChapter>());
                            Shared.Restore(process, p.Guid);
                            process.ProcessMetadata.StringLocalizationTable = p.LocalizationTable;
                            return process;
                        }

                    case PefChapter c:
                        {
                            var chapter = new Chapter(c.Name ?? "", null);
                            Shared.Restore(chapter, c.Guid);
                            return chapter;
                        }

                    case PefStep s:
                        {
                            var step = new Step(s.Name ?? "");
                            Shared.Restore(step, s.Guid);
                            // The kind is kept as the file has it: a plain step has none (spec 10.3), and the model keeps none too, so that
                            // a save does not change a value that was not changed (W29).
                            step.StepMetadata.StepType = string.IsNullOrEmpty(s.Kind) ? null : s.Kind;
                            step.Data.Description = s.Description;
                            return step;
                        }

                    case PefTransition t:
                        {
                            var transition = new Transition();
                            Shared.Restore(transition, t.Guid);
                            return transition;
                        }

                    case PefBehavior b:
                        return CreateOwned<IBehavior>(b, b.Type, b.Name, b.Params, key => new FallbackBehavior(key));

                    case PefCondition c:
                        return CreateOwned<ICondition>(c, c.Type, c.Name, c.Params, key => new FallbackCondition(key));
                }

                return null;
            }

            /// <summary>
            /// Creates a behaviour or a condition. A type key the registry does not know, a key of another kind, a forced entity and a type that
            /// cannot be created give a placeholder (plan 11.2, R16). A malformed parameter declaration of a known type is a failure (a fault in the
            /// type, not in the file).
            /// A placeholder whose key is <c>[Unmapped]</c> and whose parameters hold the original type name converts back when that type is
            /// installed as a keyed type of this kind (plan B5, W43). The original name must name exactly one installed keyed type; several give a
            /// placeholder with code <c>AmbiguousType</c>. The conversion uses the real key and the parameters without the reserved one.
            /// </summary>
            private IEntity CreateOwned<T>(PefEntity entity, string key, string name, PefNode raw, Func<string, IEntity> placeholderFor)
                where T : class, IEntity
            {
                if (!registry.TryGetType(key, out var type))
                {
                    var original = OriginalTypeName(key, raw);
                    if (original == null)
                    {
                        return Keep(entity, name, raw, placeholderFor(key), "UnknownType", Shared.UnknownKeyReason(registry, key));
                    }

                    var installed = InstalledTypesNamed(original);
                    if (installed.Count == 0)
                    {
                        return Keep(entity, name, raw, placeholderFor(key), "UnknownType", Shared.UnknownKeyReason(registry, key));
                    }

                    if (installed.Count > 1)
                    {
                        return Keep(entity, name, raw, placeholderFor(key), "AmbiguousType",
                            "the original type " + original + " names " + installed.Count + " installed types, so the key cannot be resolved.");
                    }

                    type = installed[0];
                    if (!typeof(T).IsAssignableFrom(type))
                    {
                        return Keep(entity, name, raw, placeholderFor(key), "WrongKind",
                            "the original type " + original + " is " + type.FullName + ", which is not a " + typeof(T).Name + ".");
                    }
                }

                if (!typeof(T).IsAssignableFrom(type))
                {
                    return Keep(entity, name, raw, placeholderFor(key), "WrongKind", "the key is " + type.FullName + ", which is not a " + typeof(T).Name + ".");
                }

                if (forced.TryGetValue(entity.Guid, out var problem))
                {
                    return Keep(entity, name, raw, placeholderFor(key), problem.Code, problem.Detail);
                }

                object instance;
                try
                {
                    instance = Shared.CreateInstance(type);
                }
                catch (Exception exception) when (exception is MissingMethodException || exception is TargetInvocationException)
                {
                    return Keep(entity, name, raw, placeholderFor(key), "CannotCreate", "the type cannot be created: " + exception.Message);
                }

                var owned = (T)instance;
                var data = ((IDataOwner)owned).Data;
                var set = PefParameterCatalogue.Of(data.GetType());
                if (set.Errors.Count > 0)
                {
                    foreach (var error in set.Errors)
                    {
                        Fail(entity, "MalformedParameter", error.Member + " " + error.Detail);
                    }

                    return null;
                }

                Shared.Restore(owned, entity.Guid);
                Shared.SetName(data, name ?? "");
                return owned;
            }

            /// <summary>
            /// The original type name a placeholder holds in its reserved parameter (plan B5), or null when the key is not a placeholder key or
            /// the parameter is missing or empty.
            /// </summary>
            private static string OriginalTypeName(string key, PefNode raw)
            {
                if (!PefUnmappedTypeKey.IsUnmappedKey(key) || raw == null || !raw.TryGet(PefUnmappedTypeKey.OriginalTypeParameter, out var node)
                    || node.Kind != PefNodeKind.Text || string.IsNullOrWhiteSpace(node.AsText))
                {
                    return null;
                }

                return node.AsText.Trim();
            }

            /// <summary>
            /// The installed keyed types a placeholder's original type name names (plan B5). A name that resolves to a loaded type gives that
            /// type; otherwise every keyed type with the same full name, without assembly, is a candidate. Types without a key are not installed
            /// for this purpose, because a save could not write their key.
            /// </summary>
            private List<Type> InstalledTypesNamed(string original)
            {
                Type exact = null;
                try
                {
                    exact = Type.GetType(original, false);
                }
                catch (Exception)
                {
                    // A name the runtime cannot parse or load names no type here.
                    exact = null;
                }

                if (exact != null)
                {
                    return registry.TryGetKey(exact, out _) ? new List<Type> { exact } : new List<Type>();
                }

                return registry.KeyedTypesNamed(PefUnmappedTypeKey.WithoutAssembly(original)).ToList();
            }

            /// <summary>
            /// The parameters of a placeholder that converted back without the reserved original type name (plan B5). Other keys keep their order.
            /// </summary>
            private static PefNode WithoutOriginalType(PefNode raw)
            {
                var result = PefNode.Mapping();
                for (var i = 0; i < raw.Count; i++)
                {
                    if (raw.Keys[i] != PefUnmappedTypeKey.OriginalTypeParameter)
                    {
                        result.Add(raw.Keys[i], raw.ValueAt(i));
                    }
                }

                return result;
            }

            /// <summary>
            /// Keeps an entity as a placeholder: it takes the name and the parameters of the file, and one message says why (plan W31a).
            /// </summary>
            private IEntity Keep(PefEntity entity, string name, PefNode raw, IEntity placeholder, string code, string detail)
            {
                Shared.Restore(placeholder, entity.Guid);
                var parameters = raw == null ? PefNode.Mapping() : PefNodeCopy.Clone(raw);
                if (placeholder is FallbackBehavior behavior)
                {
                    behavior.Data.Name = name ?? "";
                    behavior.Parameters = parameters;
                }
                else if (placeholder is FallbackCondition condition)
                {
                    condition.Data.Name = name ?? "";
                    condition.Parameters = parameters;
                }

                placeholders.Add(new PefMessage(
                    code,
                    Describe(entity) + " is kept as a placeholder: " + detail + " Its parameters stay as the file has them, and a step that holds it does not start.",
                    null,
                    entity.Guid.ToString("D")));
                return placeholder;
            }

            private void Wire(PefEntity entity)
            {
                switch (entity)
                {
                    case PefProcess p when Owned<IProcess>(p) is IProcess process:
                        process.Data.Chapters = p.Chapters.Select(item => Owned<IChapter>(item)).Where(chapter => chapter != null).ToList();
                        break;

                    case PefChapter c when Owned<IChapter>(c) is IChapter chapter:
                        {
                            var steps = c.Steps.Select(item => Owned<IStep>(item)).Where(step => step != null).ToList();
                            chapter.Data.Steps = steps;
                            if (c.StartStep.HasValue)
                            {
                                var first = steps.FirstOrDefault(step => step.Id == c.StartStep.Value);
                                if (first != null)
                                {
                                    chapter.Data.FirstStep = first;
                                }
                                else
                                {
                                    Fail(c, "Dangling", "startStep " + c.StartStep.Value.ToString("D") + " names no step of this chapter.");
                                }
                            }

                            break;
                        }

                    case PefStep s when Owned<IStep>(s) is IStep step:
                        {
                            foreach (var behavior in s.Behaviors.Select(item => Owned<IBehavior>(item)).Where(behavior => behavior != null))
                            {
                                step.Data.Behaviors.Data.Behaviors.Add(behavior);
                            }

                            foreach (var transition in s.Transitions.Select(item => Owned<ITransition>(item)).Where(transition => transition != null))
                            {
                                step.Data.Transitions.Data.Transitions.Add(transition);
                            }

                            WireUnlock(s, step);
                            break;
                        }

                    case PefTransition t when Owned<ITransition>(t) is ITransition transition:
                        {
                            foreach (var condition in t.Conditions.Select(item => Owned<ICondition>(item)).Where(condition => condition != null))
                            {
                                transition.Data.Conditions.Add(condition);
                            }

                            if (t.To.HasValue)
                            {
                                if (entities.TryGetValue(t.To.Value, out var target) && target is IStep targetStep && transition is Transition concrete)
                                {
                                    concrete.Data.TargetStepReference.Set(targetStep);
                                }
                                else if (externalReferences && transition is Transition plain)
                                {
                                    plain.Data.TargetStepReference.Set(t.To.Value);
                                }
                                else
                                {
                                    Fail(t, "Dangling", "to " + t.To.Value.ToString("D") + " names no step of the process.");
                                }
                            }

                            break;
                        }

                    case PefBehavior b when Owned<IBehavior>(b) is IBehavior behavior:
                        {
                            if (behavior is FallbackBehavior placeholder)
                            {
                                // A placeholder keeps the behaviours and the chapters of the file as its children: behaviours first, each in file order.
                                var children = new List<IEntity>();
                                children.AddRange(b.Behaviors.Select(item => Owned<IBehavior>(item)).Where(child => child != null));
                                children.AddRange(b.Chapters.Select(item => Owned<IChapter>(item)).Where(child => child != null));
                                placeholder.Data.Children = children;
                                break;
                            }

                            if (b.Behaviors.Count > 0)
                            {
                                var children = b.Behaviors.Select(item => Owned<IBehavior>(item)).Where(child => child != null).ToList();
                                if (!SetChildBehaviors(behavior, children))
                                {
                                    Reject(b, "BadChildren", "the type holds no child behaviours, so its " + b.Behaviors.Count + " child behaviour(s) cannot be loaded.");
                                }
                            }

                            break;
                        }
                }
            }

            private T Owned<T>(PefEntity entity) where T : class
            {
                return created.TryGetValue(entity, out var made) ? made as T : null;
            }

            private bool SetChildBehaviors(IBehavior behavior, List<IBehavior> children)
            {
                var data = ((IDataOwner)behavior).Data;
                var property = data.GetType().GetProperty("Behaviors");
                if (property == null || !property.CanWrite || !property.PropertyType.IsAssignableFrom(typeof(List<IBehavior>)))
                {
                    return false;
                }

                property.SetValue(data, children);
                return true;
            }

            /// <summary>
            /// Reads the unlock entries of a step (plan 10.4). An entry's objects are groups when the entry has no property types or when the
            /// caller says so (<c>isGroup</c>); a group takes the property types of its entries, an object one entry per property. Unknown
            /// property keys are kept in the record only, and the runtime ignores them (plan 10.4, W11). The entries are kept in the record in
            /// file order, with the group classification, for the next save (R14).
            /// </summary>
            private void WireUnlock(PefStep s, IStep step)
            {
                var lockable = ((IDataOwner)step).Data as ILockableStepData;

                var groupGuids = new HashSet<Guid>();
                foreach (var entry in s.Unlock)
                {
                    foreach (var text in entry.Objects)
                    {
                        if (Guid.TryParse(text, out var guid) && (entry.Properties.Count == 0 || (isGroup != null && isGroup(guid))))
                        {
                            groupGuids.Add(guid);
                        }
                    }
                }

                record.SetUnlock(s.Guid, s.Unlock, groupGuids);

                if (lockable == null)
                {
                    if (s.Unlock.Count > 0)
                    {
                        Fail(s, "UnsupportedValue", "the step type holds no unlock entries.");
                    }

                    return;
                }

                var toUnlock = new List<LockablePropertyReference>();
                var pairs = new HashSet<string>(StringComparer.Ordinal);
                var groupTypes = new Dictionary<Guid, List<Type>>();
                foreach (var entry in s.Unlock)
                {
                    foreach (var text in entry.Objects)
                    {
                        if (!Guid.TryParse(text, out var guid))
                        {
                            Fail(s, "BadValue", "'" + text + "' is not an object GUID.");
                            continue;
                        }

                        if (groupGuids.Contains(guid) && !groupTypes.ContainsKey(guid))
                        {
                            groupTypes[guid] = new List<Type>();
                        }

                        foreach (var key in entry.Properties)
                        {
                            if (!registry.TryGetType(key, out var type))
                            {
                                continue;
                            }

                            if (groupGuids.Contains(guid))
                            {
                                if (!groupTypes[guid].Contains(type))
                                {
                                    groupTypes[guid].Add(type);
                                }
                            }
                            else if (pairs.Add(guid.ToString("D") + "|" + key))
                            {
                                toUnlock.Add(new LockablePropertyReference
                                {
                                    TargetObject = new SingleSceneObjectReference(guid),
                                    Type = type.AssemblyQualifiedName
                                });
                            }
                        }
                    }
                }

                lockable.ToUnlock = toUnlock;
                lockable.GroupsToUnlock = groupTypes.ToDictionary(pair => pair.Key, pair => (IEnumerable<Type>)pair.Value);
            }

            /// <summary>
            /// Reads the parameters of a known behaviour or condition into its data. A value the type cannot hold rejects the entity for this run
            /// (plan B7, B3). A placeholder has no data to fill: it keeps its parameters as they are.
            /// </summary>
            private void ApplyParameters(PefEntity entity)
            {
                if (!(Owned<IEntity>(entity) is IEntity owner) || owner is FallbackBehavior || owner is FallbackCondition)
                {
                    return;
                }

                var data = ((IDataOwner)owner).Data;
                var set = PefParameterCatalogue.Of(data.GetType());
                var raw = entity is PefBehavior behavior ? behavior.Params : ((PefCondition)entity).Params;
                var typeKey = entity is PefBehavior behaviorEntity ? behaviorEntity.Type : ((PefCondition)entity).Type;
                // A placeholder that converted back (plan B5) keeps no reserved original type name: the real type has no such parameter.
                record.SetParameters(entity.Guid, PefUnmappedTypeKey.IsUnmappedKey(typeKey) ? WithoutOriginalType(raw) : raw);

                for (var i = 0; i < raw.Count; i++)
                {
                    var key = raw.Keys[i];
                    if (!set.TryFind(key, out var member))
                    {
                        continue;
                    }

                    object value;
                    try
                    {
                        value = PefMemberValues.FromNode(member, raw.ValueAt(i), entity.Guid.ToString("D") + "/" + key, context);
                        PefMemberValues.KeepRead(data, member, raw.ValueAt(i), value);
                    }
                    catch (PefValueException exception)
                    {
                        Reject(entity, exception.Kind == PefValueErrorKind.UnknownEntity ? "Dangling" : "BadValue", member.Member + ": " + exception.Detail);
                        continue;
                    }

                    if (value is EntityReference reference && !entities.ContainsKey(reference.ReferencedId) && !externalReferences)
                    {
                        Reject(entity, "Dangling", member.Member + " names " + reference.ReferencedId.ToString("D") + ", which is not in the process.");
                        continue;
                    }

                    if (member.CanSet)
                    {
                        member.Set(data, value);
                    }
                    else if (value is EntityReference fresh && member.Get(data) is EntityReference existing)
                    {
                        existing.GetType().GetMethod("Set", new[] { typeof(Guid) }).Invoke(existing, new object[] { fresh.ReferencedId });
                    }
                    else
                    {
                        Reject(entity, "BadValue", member.Member + " is read-only, so the value cannot be loaded.");
                    }
                }
            }

            /// <summary>
            /// The chapters a behaviour owns must be the ones its parameters run (spec 8.5 and 10.8). A chapter that nothing runs has no place in
            /// the runtime model, and a chapter that is run but not owned is not allowed. A violation rejects the behaviour (plan B3, B6).
            /// </summary>
            private void CheckOwnedChapters(PefBehavior behavior)
            {
                var owner = Owned<IBehavior>(behavior);
                if (owner == null || owner is FallbackBehavior)
                {
                    return;
                }

                var runs = new HashSet<Guid>(Shared.ChildrenOf(((IDataOwner)owner).Data).OfType<IChapter>().Select(chapter => chapter.Id));
                var owned = new HashSet<Guid>(behavior.Chapters.Select(chapter => chapter.Guid));

                foreach (var chapter in behavior.Chapters)
                {
                    if (!runs.Contains(chapter.Guid))
                    {
                        Reject(behavior, "BadChapter", "owns chapter " + chapter.Guid.ToString("D") + " that no parameter runs.");
                    }
                }

                foreach (var id in runs.Where(id => !owned.Contains(id)))
                {
                    Reject(behavior, "BadChapter", "runs chapter " + id.ToString("D") + " that it does not own (spec 10.8).");
                }
            }

            /// <summary>
            /// Marks a known entity whose data its type cannot hold. The run is discarded, and the entity is kept as a placeholder in the next run.
            /// </summary>
            private void Reject(PefEntity entity, string code, string detail)
            {
                if (!rejected.ContainsKey(entity.Guid))
                {
                    rejected.Add(entity.Guid, new Problem(code, detail));
                }
            }

            private void Fail(PefEntity entity, string code, string detail)
            {
                failures.Add(new PefMessage(code, Describe(entity) + ": " + detail, null, entity.Guid.ToString("D")));
            }

            private string Describe(PefEntity entity)
            {
                var kind = KindOf(entity);
                var typeText = entity is PefBehavior behavior ? " (" + behavior.Type + ")" : entity is PefCondition condition ? " (" + condition.Type + ")" : "";
                return kind + " " + entity.Guid.ToString("D") + typeText;
            }

            private static string KindOf(PefEntity entity)
            {
                switch (entity)
                {
                    case PefProcess _:
                        return "process";
                    case PefChapter _:
                        return "chapter";
                    case PefStep _:
                        return "step";
                    case PefTransition _:
                        return "transition";
                    case PefBehavior _:
                        return "behaviour";
                    default:
                        return "condition";
                }
            }
        }
    }
}
