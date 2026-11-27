using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts one parameter value, a resource key as a resource and anything else through the value converters (plan task 3.4).
    /// </summary>
    internal static class PefMemberValues
    {
        /// <summary>
        /// Reports each non-public data member that holds a value: the pef form does not hold it, so it is left out and reported lossy (plan R18,
        /// W38e). Called once per written instance, never for a fresh default instance.
        /// </summary>
        public static void ReportSkipped(PefParameterSet set, object value, string path, PefValueContext context)
        {
            foreach (var skipped in set.Skipped)
            {
                if (skipped.Holds(value))
                {
                    context.ReportLossy(
                        skipped.Member + " is not public, so the pef form does not hold it; its value is left out.", path + "/" + skipped.Name);
                }
            }
        }

        /// <summary>
        /// Writes a non-null member value. A Unity asset (a <c>UnityEngine.Object</c>, such as a clip) is written as <c>{ Mime, Path }</c> when the
        /// context has the editor's asset locator (W39); otherwise it is reported as lossy and left out, never written as an empty mapping and
        /// never failing the save.
        /// </summary>
        public static PefNode ToNode(PefParameterMember member, object owner, object value, string path, PefValueContext context)
        {
            if (value == null)
            {
                // An asset whose file was missing on read is written back as read until the author sets an asset (W52a).
                return IsAssetMember(member) && TryKept(owner, member, out KeptValue missing) && missing.Key == null ? missing.Node : null;
            }

            if (value is UnityEngine.Object asset)
            {
                Forget(owner, member);
                return PefResourceValues.ToAssetNode(asset, member.Member, path, context);
            }

            if (member.IsResourcePath)
            {
                // A key that is unchanged since the read keeps the path as read, also when its file is missing or moved (W52b).
                if (TryKept(owner, member, out KeptValue kept) && kept.Key == (string)value)
                {
                    return kept.Node;
                }

                Forget(owner, member);
                return PefResourceValues.ToNode((string)value, path, context);
            }

            return context.ToNode(value, member.ValueType, path);
        }

        /// <summary>
        /// Reads a member value from a node.
        /// </summary>
        public static object FromNode(PefParameterMember member, PefNode node, string path, PefValueContext context)
        {
            if (member.IsResourcePath)
            {
                return PefResourceValues.FromNode(node, path, context);
            }

            return context.FromNode(node, member.ValueType, path);
        }

        /// <summary>
        /// Keeps what was read for a member of the owner, once the owner holds the value (W52). A resource key is kept with its node; an asset
        /// whose file was not found is kept with its node and no value. Any other read keeps nothing.
        /// </summary>
        public static void KeepRead(object owner, PefParameterMember member, PefNode node, object value)
        {
            if (owner == null || node == null)
            {
                return;
            }

            if (member.IsResourcePath)
            {
                Remember(owner, member, new KeptValue((string)value, node));
            }
            else if (IsAssetMember(member) && value == null)
            {
                Remember(owner, member, new KeptValue(null, node));
            }
            else
            {
                Forget(owner, member);
            }
        }

        private static bool IsAssetMember(PefParameterMember member)
        {
            return typeof(UnityEngine.Object).IsAssignableFrom(member.ValueType);
        }

        private static bool TryKept(object owner, PefParameterMember member, out KeptValue kept)
        {
            kept = null;
            return owner != null && Kept.TryGetValue(owner, out var byMember) && byMember.TryGetValue(member.Member, out kept);
        }

        private static void Remember(object owner, PefParameterMember member, KeptValue kept)
        {
            var byMember = Kept.GetValue(owner, _ => new Dictionary<string, KeptValue>(StringComparer.Ordinal));
            byMember[member.Member] = kept;
        }

        private static void Forget(object owner, PefParameterMember member)
        {
            if (owner != null && Kept.TryGetValue(owner, out var byMember))
            {
                byMember.Remove(member.Member);
            }
        }

        /// <summary>
        /// A resource key or an asset as read: the key (null for a missing asset) and the node the file had.
        /// </summary>
        private sealed class KeptValue
        {
            public KeptValue(string key, PefNode node)
            {
                Key = key;
                Node = node;
            }

            public string Key { get; }

            public PefNode Node { get; }
        }

        // Kept values by owner: they live as long as the owner, so a load followed by a save of the same objects writes them back (W52).
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<string, KeptValue>> Kept =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object, Dictionary<string, KeptValue>>();
    }

    /// <summary>
    /// Maps the parameters of a complex value (a sub-chapter, an audio data, an operation) to a mapping and back (spec 11.3). The members are the
    /// same as for a data class (<see cref="PefParameterCatalogue"/>). A value is created from its constructor when it has no parameterless one,
    /// with the members matched to the constructor's parameters by name.
    /// </summary>
    internal sealed class PefParameterObjectMapper : IPefObjectMapper
    {
        /// <inheritdoc />
        public PefNode ToMembers(object value, Type type, string path, PefValueContext context)
        {
            var set = PefParameterCatalogue.Of(type);
            set.ThrowIfMalformed();

            var node = PefNode.Mapping();
            foreach (var member in set.Members)
            {
                var memberValue = member.Get(value);
                var child = PefMemberValues.ToNode(member, value, memberValue, path + "/" + member.Name, context);
                if (child != null)
                {
                    node.Add(member.Name, child);
                }
            }

            PefMemberValues.ReportSkipped(set, value, path, context);
            return node;
        }

        /// <inheritdoc />
        public object FromMembers(PefNode members, Type type, string path, PefValueContext context)
        {
            var set = PefParameterCatalogue.Of(type);
            set.ThrowIfMalformed();

            var values = new Dictionary<PefParameterMember, object>();
            var nodes = new Dictionary<PefParameterMember, PefNode>();
            for (var i = 0; i < members.Count; i++)
            {
                var key = members.Keys[i];
                if (!set.TryFind(key, out var member))
                {
                    throw new PefValueException(PefValueErrorKind.UnknownName, path + "/" + key, type.Name + " has no parameter '" + key + "'.");
                }

                nodes[member] = members.ValueAt(i);
                values[member] = PefMemberValues.FromNode(member, members.ValueAt(i), path + "/" + key, context);
            }

            var parameterless = type.GetConstructor(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            if (parameterless != null)
            {
                var created = parameterless.Invoke(null);
                foreach (var pair in values)
                {
                    pair.Key.Set(created, pair.Value);
                    PefMemberValues.KeepRead(created, pair.Key, nodes.TryGetValue(pair.Key, out var read) ? read : null, pair.Value);
                }

                return created;
            }

            return CreateFromConstructor(type, values, nodes, path);
        }

        private static object CreateFromConstructor(Type type, Dictionary<PefParameterMember, object> values, Dictionary<PefParameterMember, PefNode> nodes, string path)
        {
            ConstructorInfo best = null;
            object[] bestArguments = null;
            var bestUsed = new HashSet<PefParameterMember>();

            foreach (var constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                var parameters = constructor.GetParameters();
                var arguments = new object[parameters.Length];
                var used = new HashSet<PefParameterMember>();
                var fits = true;

                for (var i = 0; i < parameters.Length && fits; i++)
                {
                    var match = values.Keys.FirstOrDefault(member =>
                        string.Equals(member.Name, parameters[i].Name, StringComparison.OrdinalIgnoreCase)
                        && (values[member] == null || parameters[i].ParameterType.IsInstanceOfType(values[member])));

                    if (match != null)
                    {
                        arguments[i] = values[match];
                        used.Add(match);
                    }
                    else if (parameters[i].HasDefaultValue)
                    {
                        arguments[i] = parameters[i].DefaultValue;
                    }
                    else
                    {
                        fits = false;
                    }
                }

                if (fits && (best == null || used.Count > bestUsed.Count))
                {
                    best = constructor;
                    bestArguments = arguments;
                    bestUsed = used;
                }
            }

            if (best == null)
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, type + " has no constructor that takes these parameters.");
            }

            var created = best.Invoke(bestArguments);
            foreach (var pair in values.Where(pair => !bestUsed.Contains(pair.Key)))
            {
                if (!pair.Key.CanSet)
                {
                    throw new PefValueException(PefValueErrorKind.Unsupported, path, pair.Key.Member + " is read-only.");
                }

                pair.Key.Set(created, pair.Value);
            }

            foreach (var pair in values)
            {
                PefMemberValues.KeepRead(created, pair.Key, nodes.TryGetValue(pair.Key, out var read) ? read : null, pair.Value);
            }

            return created;
        }
    }

    /// <summary>
    /// Finds the entities of a process by GUID while a process is read (plan task 3.4): an entity reference in a parameter becomes the entity
    /// object.
    /// </summary>
    internal sealed class PefEntityLookup : IPefEntityLookup
    {
        private readonly IReadOnlyDictionary<Guid, IEntity> entities;

        /// <summary>
        /// Creates the lookup over the entities created so far.
        /// </summary>
        public PefEntityLookup(IReadOnlyDictionary<Guid, IEntity> entities)
        {
            this.entities = entities ?? throw new ArgumentNullException(nameof(entities));
        }

        /// <inheritdoc />
        public bool TryGetEntity(Guid id, Type declaredType, out object entity)
        {
            if (entities.TryGetValue(id, out var found) && declaredType.IsInstanceOfType(found))
            {
                entity = found;
                return true;
            }

            entity = null;
            return false;
        }
    }
}
