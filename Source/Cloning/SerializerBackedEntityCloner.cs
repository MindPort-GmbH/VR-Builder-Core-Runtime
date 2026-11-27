// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.Serialization;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Cloning
{
    /// <summary>
    /// Creates independent entity copies by writing their owned graph as a YAML fragment (plan 6.2) and reading it back, then regenerating IDs and
    /// remapping internal references. Placeholders of unknown types are copied too, and the copy of a step holding one refuses to start.
    /// </summary>
    public sealed class SerializerBackedEntityCloner : IEntityCloner
    {
        private static ProcessTypeRegistry defaultRegistry;

        private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
        {
            public static ReferenceComparer<T> Instance { get; } = new ReferenceComparer<T>();

            public bool Equals(T left, T right)
            {
                return ReferenceEquals(left, right);
            }

            public int GetHashCode(T value)
            {
                return RuntimeHelpers.GetHashCode(value);
            }
        }

        private sealed class CloneContext : IEntityCloneContext
        {
            private readonly IReadOnlyDictionary<Guid, IEntity> copiesBySourceId;
            private readonly IReadOnlyDictionary<Guid, IEntity> objectReferenceTargetsBySourceId;

            public CloneContext(IReadOnlyDictionary<Guid, IEntity> copiesBySourceId,
                IReadOnlyDictionary<Guid, IEntity> objectReferenceTargetsBySourceId)
            {
                this.copiesBySourceId = copiesBySourceId;
                this.objectReferenceTargetsBySourceId = objectReferenceTargetsBySourceId;
            }

            public Guid RemapId(Guid sourceId)
            {
                return copiesBySourceId.TryGetValue(sourceId, out IEntity copy) ? copy.Id : sourceId;
            }

            public bool TryResolveEntity<TEntity>(Guid sourceId, out TEntity entity) where TEntity : class, IEntity
            {
                if (objectReferenceTargetsBySourceId.TryGetValue(sourceId, out IEntity sourceTarget) == false)
                {
                    entity = null;
                    return false;
                }

                IEntity resolvedEntity = copiesBySourceId.TryGetValue(sourceId, out IEntity copy) ? copy : sourceTarget;
                entity = resolvedEntity as TEntity;
                return entity != null;
            }
        }

        private static readonly HashSet<Type> LoggedFallbacks = new HashSet<Type>();

        private readonly IProcessSerializer serializer;
        private readonly ProcessTypeRegistry registry;
        private readonly Func<ProcessTypeRegistry> registryFactory;
        private readonly Func<string, string> fragmentFilter;

        /// <summary>
        /// Creates the cloner with the type keys of the loaded assemblies. The keys are read when the first clone runs, and a failure there is not kept.
        /// </summary>
        /// <param name="serializer">The serializer of clones that a fragment cannot hold (plan W45a).</param>
        /// <exception cref="ArgumentNullException"><paramref name="serializer"/> is null.</exception>
        public SerializerBackedEntityCloner(IProcessSerializer serializer) : this(serializer, null, null, null)
        {
        }

        /// <summary>
        /// Creates the cloner with the given type keys.
        /// </summary>
        /// <param name="serializer">The serializer of clones that a fragment cannot hold (plan W45a).</param>
        /// <param name="registry">The type keys; null means the keys of the loaded assemblies.</param>
        /// <exception cref="ArgumentNullException"><paramref name="serializer"/> is null.</exception>
        public SerializerBackedEntityCloner(IProcessSerializer serializer, ProcessTypeRegistry registry) : this(serializer, registry, null, null)
        {
        }

        /// <param name="registryFactory">Builds the type keys when no registry is given. Null means the keys of the loaded assemblies.</param>
        /// <param name="fragmentFilter">Changes the fragment text before it is read. Null means no change. Tests use it to make a copy fail.</param>
        internal SerializerBackedEntityCloner(IProcessSerializer serializer, ProcessTypeRegistry registry,
            Func<ProcessTypeRegistry> registryFactory, Func<string, string> fragmentFilter)
        {
            this.serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            this.registry = registry;
            this.registryFactory = registryFactory;
            this.fragmentFilter = fragmentFilter;
        }

        /// <summary>
        /// Copies the entity through a YAML fragment (plan 6.2). Returns null when the fragment cannot hold the entity: a type without a key, a value
        /// the fragment cannot write, or a value the mapper refuses (plan W45a). The caller then uses the serializer.
        /// </summary>
        private IEntity CopyThroughFragment<TEntity>(TEntity source, IReadOnlyList<IEntity> sourceEntities, IReadOnlyCollection<EntityReference> sourceReferences)
            where TEntity : class, IEntity
        {
            try
            {
                // The export must leave nothing out (any mapper message refuses it), and the copy may hold only the placeholders the source holds.
                string fragment = PefFragmentCodec.Write(source, Registry, null, out _);
                if (fragmentFilter != null)
                {
                    fragment = fragmentFilter(fragment);
                }

                IEntity copy = PefFragmentCodec.Read(fragment, Registry, out IReadOnlyList<string> placeholders, out _);
                int sourcePlaceholders = sourceEntities.Count(entity => entity is FallbackBehavior || entity is FallbackCondition);
                if (placeholders.Count != sourcePlaceholders)
                {
                    throw new PefFragmentNotExpressibleException("The copy would hold " + placeholders.Count + " placeholder(s), the source holds " + sourcePlaceholders + ".");
                }

                // The copy gets the deserialization callbacks the serializer would run (plan W29), so that its state matches a serialized copy.
                RunDeserializedCallbacks(GetOwnedEntities(copy));

                // A reference that the fragment read back differently (type or identifier, plan W29) refuses the fragment: the serializer makes the copy.
                // Identity of outside targets is not compared here: the remap after the copy sets them from the source objects.
                if (!SameReferences(sourceReferences, GetEntityReferences(GetOwnedEntities(copy))))
                {
                    throw new PefFragmentNotExpressibleException("The copy's entity references differ from the source's.");
                }

                return copy;
            }
            catch (Exception exception) when (IsFragmentRefusal(exception))
            {
                LogFallback(exception);
                return null;
            }
        }

        /// <summary>
        /// The failures that send a clone to the serializer (plan W45a, W29): a fragment that cannot be made, read or built, including a type registry
        /// that cannot be built. A failure of the serializer itself is not caught.
        /// </summary>
        private static bool IsFragmentRefusal(Exception exception)
        {
            return exception is MissingTypeKeyException
                || exception is PefFragmentNotExpressibleException
                || exception is PefValueException
                || exception is PefMappingException
                || exception is ProcessTypeRegistryException
                || exception is InvalidDataException
                || exception is NullReferenceException
                || exception is InvalidOperationException
                || exception is InvalidCastException
                || exception is ArgumentException
                || exception is TargetInvocationException;
        }

        /// <summary>
        /// Logs a fallback once per kind of failure. A missing type key is the expected case and is not logged, so a codec bug stays visible.
        /// </summary>
        private static void LogFallback(Exception exception)
        {
            if (exception is MissingTypeKeyException)
            {
                return;
            }

            lock (LoggedFallbacks)
            {
                if (!LoggedFallbacks.Add(exception.GetType()))
                {
                    return;
                }
            }

            UnityEngine.Debug.LogWarning("A clone was made through the serializer, because its YAML fragment could not be made ("
                + exception.GetType().Name + "): " + exception.Message);
        }

        /// <summary>
        /// Copies the entity through the configured serializer, the way clones were made before fragments (plan W45a).
        /// </summary>
        private IEntity CopyThroughSerializer<TEntity>(TEntity source) where TEntity : class, IEntity
        {
            // Process and chapter serializers flatten step links before writing the graph.
            byte[] serializedEntity = source switch
            {
                IProcess process => serializer.ProcessToByteArray(process),
                IChapter chapter => serializer.ChapterToByteArray(chapter),
                _ => serializer.EntityToByteArray(source)
            };
            if (serializedEntity == null)
            {
                throw new InvalidOperationException("The configured serializer returned no data while cloning an entity.");
            }

            return source switch
            {
                IProcess _ => serializer.ProcessFromByteArray(serializedEntity),
                IChapter _ => serializer.ChapterFromByteArray(serializedEntity),
                _ => serializer.EntityFromByteArray(serializedEntity)
            };
        }

        private ProcessTypeRegistry Registry
        {
            get
            {
                if (registry != null)
                {
                    return registry;
                }

                if (registryFactory != null)
                {
                    return registryFactory();
                }

                if (defaultRegistry == null)
                {
                    defaultRegistry = ProcessTypeRegistry.FromLoadedAssemblies();
                }

                return defaultRegistry;
            }
        }

        /// <inheritdoc />
        public TEntity Clone<TEntity>(TEntity source) where TEntity : class, IEntity
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            IReadOnlyList<IEntity> sourceEntities = GetOwnedEntities(source);
            IReadOnlyDictionary<Guid, IEntity> sourceEntitiesById = IndexEntitiesById(sourceEntities, "source");
            IReadOnlyCollection<EntityReference> sourceReferences = GetEntityReferences(sourceEntities);
            IReadOnlyDictionary<Guid, IEntity> objectReferenceTargetsBySourceId = IndexObjectReferenceTargets(sourceReferences);

            IEntity deserializedEntity = CopyThroughFragment(source, sourceEntities, sourceReferences) ?? CopyThroughSerializer(source);

            if (deserializedEntity is not TEntity copy)
            {
                throw new InvalidOperationException($"The configured copy returned '{deserializedEntity?.GetType().FullName ?? "null"}' while cloning '{source.GetType().FullName}'.");
            }

            IReadOnlyList<IEntity> copiedEntities = GetOwnedEntities(copy);
            IReadOnlyDictionary<Guid, IEntity> copiedEntitiesByOldId = IndexEntitiesById(copiedEntities, "copied");
            ValidateCopiedGraph(sourceEntities, sourceEntitiesById, copiedEntitiesByOldId);
            IReadOnlyCollection<EntityReference> copiedReferences = GetEntityReferences(copiedEntities);
            ValidateCopiedReferences(sourceReferences, copiedReferences);
            IReadOnlyList<KeyValuePair<EntityReference, Guid>> copiedReferencesWithOldIds = copiedReferences
                .Select(reference => new KeyValuePair<EntityReference, Guid>(reference, reference.ReferencedId))
                .ToList();

            HashSet<Guid> regeneratedIds = new HashSet<Guid>();

            foreach (IEntity sourceEntity in sourceEntities)
            {
                IEntity copiedEntity = copiedEntitiesByOldId[sourceEntity.Id];
                copiedEntity.RegenerateId();

                if (copiedEntity.Id == Guid.Empty || sourceEntitiesById.ContainsKey(copiedEntity.Id) || regeneratedIds.Add(copiedEntity.Id) == false)
                {
                    throw new InvalidOperationException($"Regenerating the identifier of '{copiedEntity.GetType().FullName}' produced the invalid or conflicting identifier '{copiedEntity.Id}'.");
                }
            }

            CloneContext context = new CloneContext(copiedEntitiesByOldId, objectReferenceTargetsBySourceId);
            foreach (KeyValuePair<EntityReference, Guid> copiedReference in copiedReferencesWithOldIds)
            {
                copiedReference.Key.Remap(copiedReference.Value, context);
            }

            return copy;
        }

        private static IReadOnlyList<IEntity> GetOwnedEntities(IEntity root)
        {
            List<IEntity> entities = new List<IEntity>();
            HashSet<IEntity> visited = new HashSet<IEntity>(ReferenceComparer<IEntity>.Instance);
            CollectOwnedEntities(root, entities, visited);
            return entities;
        }

        private static void CollectOwnedEntities(IEntity entity, ICollection<IEntity> entities, ISet<IEntity> visited)
        {
            if (entity == null || visited.Add(entity) == false)
            {
                return;
            }

            entities.Add(entity);

            if (entity is IDataOwner dataOwner && dataOwner.Data is IEntityCollectionData collectionData)
            {
                foreach (IEntity child in collectionData.GetChildren() ?? Enumerable.Empty<IEntity>())
                {
                    CollectOwnedEntities(child, entities, visited);
                }
            }
        }

        private static IReadOnlyDictionary<Guid, IEntity> IndexEntitiesById(IEnumerable<IEntity> entities, string graphName)
        {
            Dictionary<Guid, IEntity> entitiesById = new Dictionary<Guid, IEntity>();

            foreach (IEntity entity in entities)
            {
                if (entity.Id == Guid.Empty)
                {
                    throw new InvalidOperationException($"The {graphName} entity '{entity.GetType().FullName}' has an empty identifier.");
                }

                if (entitiesById.TryGetValue(entity.Id, out IEntity conflictingEntity))
                {
                    throw new InvalidOperationException($"The {graphName} entities '{conflictingEntity.GetType().FullName}' and '{entity.GetType().FullName}' share the identifier '{entity.Id}'.");
                }

                entitiesById.Add(entity.Id, entity);
            }

            return entitiesById;
        }

        private static void ValidateCopiedGraph(IReadOnlyList<IEntity> sourceEntities, IReadOnlyDictionary<Guid, IEntity> sourceEntitiesById,
            IReadOnlyDictionary<Guid, IEntity> copiedEntitiesById)
        {
            if (sourceEntitiesById.Count != copiedEntitiesById.Count || sourceEntitiesById.Keys.Any(id => copiedEntitiesById.ContainsKey(id) == false))
            {
                throw new InvalidOperationException("The configured serializer did not preserve the owned entity graph while cloning.");
            }

            foreach (IEntity sourceEntity in sourceEntities)
            {
                IEntity copiedEntity = copiedEntitiesById[sourceEntity.Id];
                if (sourceEntity.GetType() != copiedEntity.GetType())
                {
                    throw new InvalidOperationException($"The configured serializer changed entity '{sourceEntity.Id}' from type '{sourceEntity.GetType().FullName}' to '{copiedEntity.GetType().FullName}'.");
                }

                IReadOnlyList<Guid?> sourceChildIds = GetChildIds(sourceEntity);
                IReadOnlyList<Guid?> copiedChildIds = GetChildIds(copiedEntity);

                if (sourceChildIds.SequenceEqual(copiedChildIds) == false)
                {
                    throw new InvalidOperationException($"The configured serializer did not preserve the children of entity '{sourceEntity.Id}'.");
                }
            }
        }

        private static IReadOnlyList<Guid?> GetChildIds(IEntity entity)
        {
            if (entity is IDataOwner dataOwner && dataOwner.Data is IEntityCollectionData collectionData)
            {
                return (collectionData.GetChildren() ?? Enumerable.Empty<IEntity>()).Select(child => child?.Id).ToList();
            }

            return Array.Empty<Guid?>();
        }

        private static IReadOnlyDictionary<Guid, IEntity> IndexObjectReferenceTargets(IEnumerable<EntityReference> references)
        {
            Dictionary<Guid, IEntity> targetsById = new Dictionary<Guid, IEntity>();

            foreach (EntityReference reference in references.Where(reference => reference.ReferencedEntity != null))
            {
                Guid referencedId = reference.ReferencedId;
                IEntity referencedEntity = reference.ReferencedEntity;

                if (referencedId == Guid.Empty)
                {
                    throw new InvalidOperationException($"The object-backed entity reference to '{referencedEntity.GetType().FullName}' has an empty identifier.");
                }

                if (targetsById.TryGetValue(referencedId, out IEntity conflictingTarget) && ReferenceEquals(conflictingTarget, referencedEntity) == false)
                {
                    throw new InvalidOperationException($"Entity references point to different objects sharing the identifier '{referencedId}'.");
                }

                targetsById[referencedId] = referencedEntity;
            }

            return targetsById;
        }

        private static bool SameReferences(IEnumerable<EntityReference> sourceReferences, IEnumerable<EntityReference> copiedReferences)
        {
            IReadOnlyDictionary<(Type Type, Guid Id), int> sourceReferenceCounts = CountReferences(sourceReferences);
            IReadOnlyDictionary<(Type Type, Guid Id), int> copiedReferenceCounts = CountReferences(copiedReferences);

            return sourceReferenceCounts.Count == copiedReferenceCounts.Count &&
                sourceReferenceCounts.All(pair => copiedReferenceCounts.TryGetValue(pair.Key, out int copiedCount) && copiedCount == pair.Value);
        }

        private static void ValidateCopiedReferences(IEnumerable<EntityReference> sourceReferences, IEnumerable<EntityReference> copiedReferences)
        {
            if (!SameReferences(sourceReferences, copiedReferences))
            {
                throw new InvalidOperationException("The configured serializer did not preserve the entity references of the copied graph.");
            }
        }

        private static IReadOnlyDictionary<(Type Type, Guid Id), int> CountReferences(IEnumerable<EntityReference> references)
        {
            Dictionary<(Type Type, Guid Id), int> counts = new Dictionary<(Type Type, Guid Id), int>();

            foreach (EntityReference reference in references)
            {
                (Type Type, Guid Id) key = (reference.GetType(), reference.ReferencedId);
                counts[key] = counts.TryGetValue(key, out int count) ? count + 1 : 1;
            }

            return counts;
        }

        private static IReadOnlyCollection<EntityReference> GetEntityReferences(IEnumerable<IEntity> entities)
        {
            HashSet<EntityReference> references = new HashSet<EntityReference>(ReferenceComparer<EntityReference>.Instance);

            foreach (IEntity entity in entities)
            {
                if (entity is IDataOwner dataOwner)
                {
                    HashSet<object> visited = new HashSet<object>(ReferenceComparer<object>.Instance);
                    CollectEntityReferences(dataOwner.Data, references, visited);
                }
            }

            return references;
        }

        private static void CollectEntityReferences(object value, ISet<EntityReference> references, ISet<object> visited)
        {
            if (value == null)
            {
                return;
            }

            if (value is EntityReference entityReference)
            {
                references.Add(entityReference);
                return;
            }

            if (value is IEntity || value is string || value is Delegate || value is Type)
            {
                return;
            }

            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is decimal || value is Guid || value is DateTime || value is TimeSpan)
            {
                return;
            }

            if (type.IsValueType == false && visited.Add(value) == false)
            {
                return;
            }

            if (value is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    CollectEntityReferences(entry.Key, references, visited);
                    CollectEntityReferences(entry.Value, references, visited);
                }

                return;
            }

            if (value is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    CollectEntityReferences(item, references, visited);
                }

                return;
            }

            string namespaceName = type.Namespace ?? string.Empty;
            if (namespaceName.StartsWith("System", StringComparison.Ordinal) ||
                namespaceName.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                namespaceName.StartsWith("UnityEditor", StringComparison.Ordinal))
            {
                return;
            }

            foreach (FieldInfo field in GetInstanceFields(type))
            {
                CollectEntityReferences(field.GetValue(value), references, visited);
            }
        }

        /// <summary>
        /// Runs the [OnDeserialized] methods of the owned entities and of the objects in their data, as the serializer does for a copy (plan W29).
        /// Entities and entity references outside the owned tree are not entered.
        /// </summary>
        private static void RunDeserializedCallbacks(IReadOnlyList<IEntity> ownedEntities)
        {
            HashSet<object> visited = new HashSet<object>(ReferenceComparer<object>.Instance);
            foreach (IEntity entity in ownedEntities)
            {
                InvokeDeserializedCallbacks(entity);
                if (entity is IDataOwner dataOwner)
                {
                    WalkDeserialized(dataOwner.Data, visited);
                }
            }
        }

        private static void WalkDeserialized(object value, ISet<object> visited)
        {
            if (value == null || value is IEntity || value is EntityReference || value is string || value is Delegate || value is Type)
            {
                return;
            }

            Type type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is decimal || value is Guid || value is DateTime || value is TimeSpan)
            {
                return;
            }

            if (type.IsValueType == false && visited.Add(value) == false)
            {
                return;
            }

            if (value is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    WalkDeserialized(entry.Key, visited);
                    WalkDeserialized(entry.Value, visited);
                }
            }
            else if (value is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    WalkDeserialized(item, visited);
                }
            }
            else
            {
                string namespaceName = type.Namespace ?? string.Empty;
                if (namespaceName.StartsWith("System", StringComparison.Ordinal) ||
                    namespaceName.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                    namespaceName.StartsWith("UnityEditor", StringComparison.Ordinal))
                {
                    return;
                }

                foreach (FieldInfo field in GetInstanceFields(type))
                {
                    WalkDeserialized(field.GetValue(value), visited);
                }
            }

            InvokeDeserializedCallbacks(value);
        }

        private static void InvokeDeserializedCallbacks(object value)
        {
            for (Type current = value.GetType(); current != null && current != typeof(object); current = current.BaseType)
            {
                foreach (MethodInfo method in current.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(candidate => candidate.GetCustomAttribute<OnDeserializedAttribute>() != null))
                {
                    object[] arguments = method.GetParameters().Length == 1
                        ? new object[] { new StreamingContext(StreamingContextStates.Other) }
                        : Array.Empty<object>();
                    method.Invoke(value, arguments);
                }
            }
        }

        private static IEnumerable<FieldInfo> GetInstanceFields(Type type)
        {
            for (Type currentType = type; currentType != null && currentType != typeof(object); currentType = currentType.BaseType)
            {
                foreach (FieldInfo field in currentType
                    .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(field => field.IsStatic == false && field.IsNotSerialized == false))
                {
                    yield return field;
                }
            }
        }
    }
}
