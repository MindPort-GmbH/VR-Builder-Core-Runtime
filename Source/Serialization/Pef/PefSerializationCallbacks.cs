// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using VRBuilder.Core.Cloning;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Runs the serialization callbacks ([OnDeserialized] and [OnSerializing]) of the entities of a process and of the objects in their data, the way
    /// Newtonsoft JSON does for V4 (plan W29, W46). Each object gets its callbacks once per run, even when it is shared or part of a cycle.
    /// Callbacks declared on a base class run before those of the derived class. An exception of a callback is not caught: it reaches the caller
    /// wrapped in a <see cref="TargetInvocationException"/>.
    /// </summary>
    internal static class PefSerializationCallbacks
    {
        /// <summary>
        /// Runs the [OnDeserialized] callbacks of the owned tree of <paramref name="root"/>. An object's callbacks run after its data's.
        /// </summary>
        public static void RunDeserialized(IEntity root)
        {
            Run(root, typeof(OnDeserializedAttribute), afterChildren: true);
        }

        /// <summary>
        /// Runs the [OnSerializing] callbacks of the owned tree of <paramref name="root"/>. They run before any value of the tree is read for writing.
        /// </summary>
        public static void RunSerializing(IEntity root)
        {
            Run(root, typeof(OnSerializingAttribute), afterChildren: false);
        }

        /// <summary>
        /// The entity and the entities it owns, each once, in tree order. Entities and entity references outside the owned tree are not entered.
        /// </summary>
        public static IReadOnlyList<IEntity> GetOwnedEntities(IEntity root)
        {
            List<IEntity> entities = new List<IEntity>();
            HashSet<IEntity> visited = new HashSet<IEntity>(new EntityIdentityComparer());
            CollectOwnedEntities(root, entities, visited);
            return entities;
        }

        private static void Run(IEntity root, Type attribute, bool afterChildren)
        {
            HashSet<object> visited = new HashSet<object>(new ObjectIdentityComparer());
            foreach (IEntity entity in GetOwnedEntities(root))
            {
                // An entity runs its own callbacks before its data, for both attributes; the data is walked after that.
                Invoke(entity, attribute);
                if (entity is IDataOwner dataOwner)
                {
                    Walk(dataOwner.Data, visited, attribute, afterChildren);
                }
            }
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

        /// <summary>
        /// Walks a value of the data. Each object is visited once. Its callbacks run before its members (<paramref name="afterChildren"/> false)
        /// or after them (true).
        /// </summary>
        private static void Walk(object value, ISet<object> visited, Type attribute, bool afterChildren)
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

            bool isSystemType = IsSystemType(type);
            if (!afterChildren && !isSystemType)
            {
                Invoke(value, attribute);
            }

            if (value is IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    Walk(entry.Key, visited, attribute, afterChildren);
                    Walk(entry.Value, visited, attribute, afterChildren);
                }
            }
            else if (value is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    Walk(item, visited, attribute, afterChildren);
                }
            }
            else if (!isSystemType)
            {
                foreach (FieldInfo field in GetInstanceFields(type))
                {
                    Walk(field.GetValue(value), visited, attribute, afterChildren);
                }
            }

            if (afterChildren && !isSystemType)
            {
                Invoke(value, attribute);
            }
        }

        /// <summary>
        /// Calls the methods of the attribute on the object: the base classes first, each class's own methods after them.
        /// </summary>
        private static void Invoke(object value, Type attribute)
        {
            List<Type> chain = new List<Type>();
            for (Type current = value.GetType(); current != null && current != typeof(object); current = current.BaseType)
            {
                chain.Insert(0, current);
            }

            foreach (Type type in chain)
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(candidate => candidate.GetCustomAttributes(attribute, false).Length > 0))
                {
                    object[] arguments = method.GetParameters().Length == 1
                        ? new object[] { new StreamingContext(StreamingContextStates.Other) }
                        : Array.Empty<object>();
                    method.Invoke(value, arguments);
                }
            }
        }

        private static bool IsSystemType(Type type)
        {
            string namespaceName = type.Namespace ?? string.Empty;
            return namespaceName.StartsWith("System", StringComparison.Ordinal) ||
                namespaceName.StartsWith("UnityEngine", StringComparison.Ordinal) ||
                namespaceName.StartsWith("UnityEditor", StringComparison.Ordinal);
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

        private sealed class ObjectIdentityComparer : IEqualityComparer<object>
        {
            public new bool Equals(object left, object right)
            {
                return ReferenceEquals(left, right);
            }

            public int GetHashCode(object value)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
            }
        }

        private sealed class EntityIdentityComparer : IEqualityComparer<IEntity>
        {
            public bool Equals(IEntity left, IEntity right)
            {
                return ReferenceEquals(left, right);
            }

            public int GetHashCode(IEntity value)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
            }
        }
    }
}
