using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Utils.Audio;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One parameter of a data class (spec 11.3): its pef name, its value type and how the runtime reads and writes it.
    /// </summary>
    internal sealed class PefParameterMember
    {
        private readonly Func<object, object> getter;
        private readonly Action<object, object> setter;

        /// <summary>
        /// Creates the member.
        /// </summary>
        /// <param name="name">The pef parameter name.</param>
        /// <param name="member">The member as <c>Type.Member</c>, for messages.</param>
        /// <param name="valueType">The declared type of the member.</param>
        /// <param name="getter">Reads the member.</param>
        /// <param name="setter">Writes the member, or null when it is read-only.</param>
        /// <param name="isResourcePath">True when the member is a Resources key that is written as a resource (spec 11.3).</param>
        public PefParameterMember(string name, string member, Type valueType, Func<object, object> getter, Action<object, object> setter, bool isResourcePath)
        {
            Name = name;
            Member = member;
            ValueType = valueType;
            this.getter = getter;
            this.setter = setter;
            IsResourcePath = isResourcePath;
        }

        /// <summary>
        /// The pef parameter name.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// The member as <c>Type.Member</c>.
        /// </summary>
        public string Member { get; }

        /// <summary>
        /// The declared type of the member.
        /// </summary>
        public Type ValueType { get; }

        /// <summary>
        /// True when the member holds a Resources key, written as <c>{ Mime, Path }</c>.
        /// </summary>
        public bool IsResourcePath { get; }

        /// <summary>
        /// True when the member can be written.
        /// </summary>
        public bool CanSet => setter != null;

        /// <summary>
        /// Reads the member of an instance.
        /// </summary>
        public object Get(object target)
        {
            return getter(target);
        }

        /// <summary>
        /// Writes the member of an instance.
        /// </summary>
        /// <exception cref="InvalidOperationException">The member is read-only.</exception>
        public void Set(object target, object value)
        {
            if (setter == null)
            {
                throw new InvalidOperationException(Member + " is read-only.");
            }

            setter(target, value);
        }
    }

    /// <summary>
    /// A non-public data member of a data class. It is not a parameter and its value is not written; a save reports it when it holds a value.
    /// </summary>
    internal sealed class PefSkippedMember
    {
        private readonly Func<object, object> getter;

        /// <summary>
        /// Creates the skipped member.
        /// </summary>
        /// <param name="name">The member name, for the path of the report.</param>
        /// <param name="member">The member as <c>Type.Member</c>, for the message.</param>
        /// <param name="getter">Reads the member, or null when it cannot be read; an unreadable member always counts as holding a value.</param>
        public PefSkippedMember(string name, string member, Func<object, object> getter)
        {
            Name = name;
            Member = member;
            this.getter = getter;
        }

        /// <summary>
        /// The member name.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// The member as <c>Type.Member</c>.
        /// </summary>
        public string Member { get; }

        /// <summary>
        /// True when the instance holds a value in the member (or the member cannot be read).
        /// </summary>
        public bool Holds(object target)
        {
            return getter == null || getter(target) != null;
        }
    }

    /// <summary>
    /// The parameters of one data class, in parameter order, and the members that cannot be parameters (plan W32).
    /// </summary>
    internal sealed class PefParameterSet
    {
        private readonly Dictionary<string, PefParameterMember> byName;

        /// <summary>
        /// Creates the set.
        /// </summary>
        public PefParameterSet(IReadOnlyList<PefParameterMember> members, IReadOnlyList<PefMappingException> errors, IReadOnlyList<PefSkippedMember> skipped = null)
        {
            Members = members;
            Errors = errors;
            Skipped = skipped ?? new List<PefSkippedMember>().AsReadOnly();
            byName = members.ToDictionary(member => member.Name, StringComparer.Ordinal);
        }

        /// <summary>
        /// Data members that are not public, so they are not parameters. The pef form does not hold them: a save reports each one whose value is
        /// not null (plan R18, W38e), it is never dropped silently.
        /// </summary>
        public IReadOnlyList<PefSkippedMember> Skipped { get; }

        /// <summary>
        /// The parameters in order: base class first, then within a class the fields before the properties, each in metadata order (plan W38b).
        /// This is the canonical order of new entities; it is deterministic, not necessarily the order of the source text.
        /// </summary>
        public IReadOnlyList<PefParameterMember> Members { get; }

        /// <summary>
        /// Members whose parameter name is not valid, or a second member with the same name. Non-empty refuses a save (plan W32).
        /// </summary>
        public IReadOnlyList<PefMappingException> Errors { get; }

        /// <summary>
        /// Finds a parameter by its pef name.
        /// </summary>
        public bool TryFind(string name, out PefParameterMember member)
        {
            return byName.TryGetValue(name ?? "", out member);
        }

        /// <summary>
        /// Throws the first error, if there is one.
        /// </summary>
        public void ThrowIfMalformed()
        {
            if (Errors.Count > 0)
            {
                throw Errors[0];
            }
        }
    }

    /// <summary>
    /// Finds the parameters of a data class or of a value class (plan task 3.4): the <c>[DataMember]</c> properties and fields, base class first,
    /// fields before properties within a class (plan W38b), with the exclusions of the mapping rules. The result is cached per type.
    /// </summary>
    internal static class PefParameterCatalogue
    {
        /// <summary>
        /// Members that are never parameters, by name: the name (written apart), the drawer metadata, the completion flag and the obsolete
        /// optional-chapter flags (plan mapping rules).
        /// </summary>
        private static readonly HashSet<string> ExcludedNames = new HashSet<string> { "Name", "Metadata", "IsCompleted", "IsOptionalChapter" };

        private static readonly Dictionary<Type, PefParameterSet> Cache = new Dictionary<Type, PefParameterSet>();
        private static readonly object Lock = new object();

        /// <summary>
        /// The parameters of a type. Cached.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
        public static PefParameterSet Of(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            lock (Lock)
            {
                if (!Cache.TryGetValue(type, out var set))
                {
                    set = Build(type);
                    Cache[type] = set;
                }

                return set;
            }
        }

        private static PefParameterSet Build(Type type)
        {
            // First pass: the declarations that are parameters, base class first. A member that a derived class hides with 'new' (or
            // overrides) is one member: the most derived declaration takes the position of the base one, so it counts once.
            var candidates = new List<Candidate>();
            foreach (var declaring in Hierarchy(type))
            {
                var declared = new List<MemberInfo>();
                declared.AddRange(declaring.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly));
                declared.AddRange(declaring.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly));

                foreach (var info in declared.OrderBy(info => info.MetadataToken))
                {
                    if (!IsParameter(info, declaring))
                    {
                        continue;
                    }

                    var index = candidates.FindIndex(candidate => candidate.Info.Name == info.Name);
                    if (index >= 0)
                    {
                        candidates[index] = new Candidate(info, declaring);
                    }
                    else
                    {
                        candidates.Add(new Candidate(info, declaring));
                    }
                }
            }

            // Second pass: names. Two different members with one parameter name are refused (DuplicateParameter, W32).
            var members = new List<PefParameterMember>();
            var errors = new List<PefMappingException>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var candidate in candidates)
            {
                var info = candidate.Info;
                var declaring = candidate.Declaring;
                var valueType = info is PropertyInfo property ? property.PropertyType : ((FieldInfo)info).FieldType;
                var display = declaring.Name + "." + info.Name;
                var attribute = info.GetCustomAttribute<ProcessParameterAttribute>(false);
                var name = attribute == null ? info.Name : attribute.Name;

                if (attribute != null && !attribute.IsWellFormed)
                {
                    errors.Add(new PefMappingException(
                        PefMappingErrorKind.MalformedParameter,
                        display,
                        "has the parameter name '" + name + "', which is not a valid parameter name."));
                    continue;
                }

                if (!names.Add(name))
                {
                    errors.Add(new PefMappingException(
                        PefMappingErrorKind.DuplicateParameter,
                        display,
                        "has the parameter name '" + name + "', which another parameter of the type already has."));
                    continue;
                }

                members.Add(new PefParameterMember(
                    name,
                    display,
                    valueType,
                    Getter(info),
                    Setter(info),
                    declaring == typeof(ResourceAudio) && info.Name == "ResourcesPath" && valueType == typeof(string)));
            }

            return new PefParameterSet(members, errors, SkippedMembers(type));
        }

        /// <summary>
        /// The non-public <c>[DataMember]</c> fields and properties of the hierarchy. Ignored, obsolete and public members are not among them.
        /// </summary>
        private static List<PefSkippedMember> SkippedMembers(Type type)
        {
            var skipped = new List<PefSkippedMember>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var declaring in Hierarchy(type))
            {
                var infos = new List<MemberInfo>();
                infos.AddRange(declaring.GetProperties(flags).Where(property => property.GetAccessors(false).Length == 0));
                infos.AddRange(declaring.GetFields(flags).Where(field => !field.IsPublic));
                foreach (var info in infos)
                {
                    if (info.GetCustomAttribute<DataMemberAttribute>(false) == null
                        || info.GetCustomAttribute<IgnoreDataMemberAttribute>(false) != null
                        || info.GetCustomAttribute<ObsoleteAttribute>(false) != null)
                    {
                        continue;
                    }

                    skipped.Add(new PefSkippedMember(info.Name, declaring.Name + "." + info.Name, SkippedGetter(info)));
                }
            }

            return skipped;
        }

        private static Func<object, object> SkippedGetter(MemberInfo info)
        {
            if (info is PropertyInfo property)
            {
                var getter = property.GetGetMethod(true);
                return getter == null ? (Func<object, object>)null : target => getter.Invoke(target, null);
            }

            var field = (FieldInfo)info;
            return target => field.GetValue(target);
        }

        /// <summary>
        /// A parameter declaration in the hierarchy: the member and the class that declares it.
        /// </summary>
        private sealed class Candidate
        {
            public Candidate(MemberInfo info, Type declaring)
            {
                Info = info;
                Declaring = declaring;
            }

            public MemberInfo Info { get; }

            public Type Declaring { get; }
        }

        private static bool IsParameter(MemberInfo info, Type declaring)
        {
            if (info is PropertyInfo property && (!property.CanRead || property.GetGetMethod(true)?.IsStatic == true))
            {
                return false;
            }

            if (info is FieldInfo field && field.IsStatic)
            {
                return false;
            }

            var isDataMember = info.GetCustomAttribute<DataMemberAttribute>(false) != null;
            var isPinned = declaring == typeof(BehaviorSequence.EntityData) && info.Name == "IsBlocking";
            if (!isDataMember && !isPinned)
            {
                return false;
            }

            if (info.GetCustomAttribute<IgnoreDataMemberAttribute>(false) != null || info.GetCustomAttribute<ObsoleteAttribute>(false) != null)
            {
                return false;
            }

            if (ExcludedNames.Contains(info.Name))
            {
                return false;
            }

            var valueType = info is PropertyInfo p ? p.PropertyType : ((FieldInfo)info).FieldType;
            return !IsEntityCollection(valueType);
        }

        /// <summary>
        /// A list of entities is a child list, written as the <c>behaviors</c> or <c>chapters</c> of its owner, never as a parameter.
        /// </summary>
        private static bool IsEntityCollection(Type type)
        {
            if (type == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(type))
            {
                return false;
            }

            return type.GetInterfaces()
                .Concat(new[] { type })
                .Where(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(candidate => candidate.GetGenericArguments()[0])
                .Any(element => typeof(IEntity).IsAssignableFrom(element));
        }

        private static List<Type> Hierarchy(Type type)
        {
            var chain = new List<Type>();
            for (var current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                chain.Add(current);
            }

            chain.Reverse();
            return chain;
        }

        private static Func<object, object> Getter(MemberInfo info)
        {
            if (info is PropertyInfo property)
            {
                return target => property.GetValue(target);
            }

            var field = (FieldInfo)info;
            return target => field.GetValue(target);
        }

        private static Action<object, object> Setter(MemberInfo info)
        {
            if (info is PropertyInfo property)
            {
                return property.CanWrite ? (target, value) => property.SetValue(target, value) : (Action<object, object>)null;
            }

            var field = (FieldInfo)info;
            return field.IsInitOnly ? (Action<object, object>)null : (target, value) => field.SetValue(target, value);
        }
    }
}
