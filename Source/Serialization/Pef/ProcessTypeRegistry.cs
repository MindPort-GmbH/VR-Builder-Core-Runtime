using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Excludes an assembly from automatic process type discovery. Explicit registration still includes it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class ExcludeFromProcessTypeDiscoveryAttribute : Attribute
    {
    }

    /// <summary>
    /// Maps type keys (spec section 11.1) to the closed types that answer them, and back. The registry is built once from a set of types,
    /// reading their <see cref="ProcessTypeKeyAttribute"/>s. It is immutable after construction, so lookups may run on several threads.
    /// Keys are compared exactly (ordinal, case-sensitive).
    /// </summary>
    /// <remarks>
    /// Two kinds of build exist. A strict build (the constructor, <see cref="FromTypeSources"/>, <see cref="FromAssemblies"/>) refuses on any
    /// key problem: it throws a <see cref="ProcessTypeRegistryException"/> that holds every problem found, with each offending type named, so
    /// a strict writer never writes a key that resolves to the wrong type (plan W12). A tolerant build (<see cref="FromTypeSourcesTolerant"/>,
    /// <see cref="FromLoadedAssembliesTolerant"/>) leaves out every type that has a key problem, keeps every problem in <see cref="LeftOut"/>,
    /// and builds the registry from the rest (plan W47). A source whose types cannot be read completely is not an error (plan W32b): it is
    /// listed in <see cref="SkippedSources"/> with the reason.
    /// </remarks>
    public sealed class ProcessTypeRegistry
    {
        private readonly Dictionary<string, Type> typesByKey;
        private readonly Dictionary<Type, string> keysByType;
        private readonly Dictionary<Type, List<ProcessTypeRegistryError>> problemsByType;
        private readonly Dictionary<string, List<ProcessTypeRegistryError>> problemsByKey;

        /// <summary>
        /// Builds the registry from the given types. Types without a <see cref="ProcessTypeKeyAttribute"/> are ignored. Strict: any key
        /// problem refuses the build.
        /// </summary>
        /// <param name="types">The candidate types. A type that appears twice is examined once.</param>
        /// <exception cref="ArgumentNullException"><paramref name="types"/> is null.</exception>
        /// <exception cref="ArgumentException">The list holds a null entry.</exception>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found. <see cref="ProcessTypeRegistryException.Errors"/> lists all of them.</exception>
        public ProcessTypeRegistry(IEnumerable<Type> types)
            : this(types, null, tolerant: false, isCore: ProcessTypeSource.IsCoreType)
        {
        }

        private ProcessTypeRegistry(IEnumerable<Type> types, IEnumerable<ProcessTypeRegistrySkippedSource> skipped, bool tolerant,
            Func<Type, bool> isCore)
        {
            if (types == null)
            {
                throw new ArgumentNullException(nameof(types));
            }

            var errors = new List<ProcessTypeRegistryError>();
            var blame = new Dictionary<Type, List<ProcessTypeRegistryError>>();
            var entries = new List<Entry>();
            var seen = new HashSet<Type>();
            foreach (var type in types)
            {
                if (type == null)
                {
                    throw new ArgumentException("The list of types holds a null entry.", nameof(types));
                }

                if (seen.Add(type))
                {
                    Examine(type, errors, blame, entries);
                }
            }

            CheckDuplicateKeys(entries, errors, blame, isCore);
            CheckKeysPerType(entries, errors, blame);

            if (errors.Count > 0 && !tolerant)
            {
                throw new ProcessTypeRegistryException(errors);
            }

            // A tolerant build leaves out every type that carries a problem, with all its keys, so no key of a faulty type is ever answered.
            // A duplicate that a core holder keeps leaves out only the other holders. Removing entries cannot create a duplicate, so the
            // remaining keys are unique.
            LeftOut = tolerant ? errors.AsReadOnly() : new List<ProcessTypeRegistryError>().AsReadOnly();
            problemsByType = blame;
            problemsByKey = ProblemsByKey(errors, entries, blame);

            typesByKey = new Dictionary<string, Type>(StringComparer.Ordinal);
            keysByType = new Dictionary<Type, string>();
            foreach (var entry in entries.Where(entry => !blame.ContainsKey(entry.Attributed)))
            {
                typesByKey.Add(entry.Key, entry.Target);
                keysByType.Add(entry.Target, entry.Key);
            }

            SkippedSources = (skipped ?? Enumerable.Empty<ProcessTypeRegistrySkippedSource>()).ToList().AsReadOnly();
        }

        /// <summary>
        /// The number of keys in the registry.
        /// </summary>
        public int Count
        {
            get { return typesByKey.Count; }
        }

        /// <summary>
        /// The problems a tolerant build left out, in the order the types were examined. Each names the types it concerns. Empty for a
        /// strict build (which throws instead) and for a tolerant build without problems.
        /// </summary>
        public IReadOnlyList<ProcessTypeRegistryError> LeftOut { get; }

        /// <summary>
        /// The sources whose types could not be read completely, with the reason. Their loadable types are still in the registry.
        /// Empty when every source loaded completely.
        /// </summary>
        public IReadOnlyList<ProcessTypeRegistrySkippedSource> SkippedSources { get; }

        /// <summary>
        /// Builds a registry from the types of the given sources. A source that fails to load is listed in <see cref="SkippedSources"/>
        /// with the reason; its loadable types (a <see cref="ReflectionTypeLoadException"/> keeps them) are still used. Strict: any key
        /// problem refuses the build.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="sources"/> is null.</exception>
        /// <exception cref="ArgumentException">The list holds a null entry.</exception>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found.</exception>
        /// <param name="sources">The sources of types to register.</param>
        /// <returns>The registry built from the sources.</returns>
        public static ProcessTypeRegistry FromTypeSources(IEnumerable<ProcessTypeSource> sources)
        {
            return FromSources(sources, tolerant: false);
        }

        /// <summary>
        /// Builds a registry like <see cref="FromTypeSources"/>, but tolerant: a type with a key problem is left out and reported in
        /// <see cref="LeftOut"/>, and the other types are registered (plan W47). When a key is declared by exactly one core type and by
        /// other types, the core type keeps it and only the others are left out (plan W48a). Never throws for a key problem.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="sources"/> is null.</exception>
        /// <exception cref="ArgumentException">The list holds a null entry.</exception>
        /// <param name="sources">The sources of types to register.</param>
        /// <returns>The registry built from the usable types.</returns>
        public static ProcessTypeRegistry FromTypeSourcesTolerant(IEnumerable<ProcessTypeSource> sources)
        {
            return FromSources(sources, tolerant: true);
        }

        /// <summary>
        /// Builds a registry from every type of the given assemblies. See <see cref="FromTypeSources"/>.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="assemblies"/> or one of its entries is null.</exception>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found.</exception>
        /// <param name="assemblies">The assemblies containing types to register.</param>
        /// <returns>The registry built from the assemblies.</returns>
        public static ProcessTypeRegistry FromAssemblies(IEnumerable<Assembly> assemblies)
        {
            if (assemblies == null)
            {
                throw new ArgumentNullException(nameof(assemblies));
            }

            return FromTypeSources(assemblies.Select(ProcessTypeSource.FromAssembly).ToList());
        }

        /// <summary>
        /// Builds a registry from types in loaded assemblies that have not opted out. Strict. Call once and keep the result.
        /// </summary>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found.</exception>
        /// <returns>The registry built from loaded assemblies.</returns>
        public static ProcessTypeRegistry FromLoadedAssemblies()
        {
            return FromAssemblies(GetDiscoverableAssemblies());
        }

        /// <summary>
        /// Builds a registry from types in loaded assemblies that have not opted out, tolerant: types with a key problem
        /// are left out and listed in <see cref="LeftOut"/> (plan W47). This is the default registry of the V5 serializer and the cloner.
        /// Call once and keep the result.
        /// </summary>
        /// <returns>The registry built from usable types in loaded assemblies.</returns>
        public static ProcessTypeRegistry FromLoadedAssembliesTolerant()
        {
            return FromTypeSourcesTolerant(GetDiscoverableAssemblies().Select(ProcessTypeSource.FromAssembly).ToList());
        }

        private static IEnumerable<Assembly> GetDiscoverableAssemblies()
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => !assembly.IsDefined(typeof(ExcludeFromProcessTypeDiscoveryAttribute), false));
        }

        /// <summary>
        /// Finds the closed type that answers a key.
        /// </summary>
        /// <param name="key">The type key to look up.</param>
        /// <param name="type">The registered type, or null if the key is not found.</param>
        /// <returns>True if the key is registered; otherwise false.</returns>
        public bool TryGetType(string key, out Type type)
        {
            if (key == null)
            {
                type = null;
                return false;
            }

            return typesByKey.TryGetValue(key, out type);
        }

        /// <summary>
        /// Finds the key of a closed type. An open generic definition has no key of its own.
        /// </summary>
        /// <param name="type">The closed type to look up.</param>
        /// <param name="key">The registered key, or null if the type is not found.</param>
        /// <returns>True if the type is registered; otherwise false.</returns>
        public bool TryGetKey(Type type, out string key)
        {
            if (type == null)
            {
                key = null;
                return false;
            }

            return keysByType.TryGetValue(type, out key);
        }

        /// <summary>
        /// The problems a tolerant build left out for a type: the problems of the type itself, or of its open generic definition for a
        /// closed type. Empty when the type has no problem.
        /// </summary>
        internal IReadOnlyList<ProcessTypeRegistryError> ProblemsOf(Type type)
        {
            if (type != null)
            {
                if (problemsByType.TryGetValue(type, out var problems))
                {
                    return problems.AsReadOnly();
                }

                if (type.IsGenericType && problemsByType.TryGetValue(type.GetGenericTypeDefinition(), out problems))
                {
                    return problems.AsReadOnly();
                }
            }

            return new List<ProcessTypeRegistryError>().AsReadOnly();
        }

        /// <summary>
        /// The problems a tolerant build reported for a key that the registry does not answer: the problems that name the key, and those of
        /// the types that carry it. Empty when the key is answered or no problem concerns it.
        /// </summary>
        internal IReadOnlyList<ProcessTypeRegistryError> ProblemsOfKey(string key)
        {
            if (key != null && !typesByKey.ContainsKey(key) && problemsByKey.TryGetValue(key, out var problems))
            {
                return problems.AsReadOnly();
            }

            return new List<ProcessTypeRegistryError>().AsReadOnly();
        }

        /// <summary>
        /// The keyed types whose full name, without assembly, is the given name (plan B5). Several types of one name are possible in
        /// different assemblies; the caller decides what that means.
        /// </summary>
        /// <param name="fullName">A type's full name without its assembly.</param>
        internal IReadOnlyList<Type> KeyedTypesNamed(string fullName)
        {
            return keysByType.Keys.Where(type => type.FullName == fullName).ToList().AsReadOnly();
        }

        private static ProcessTypeRegistry FromSources(IEnumerable<ProcessTypeSource> sources, bool tolerant)
        {
            if (sources == null)
            {
                throw new ArgumentNullException(nameof(sources));
            }

            var types = new List<Type>();
            var skipped = new List<ProcessTypeRegistrySkippedSource>();
            var coreByType = new Dictionary<Type, bool>();
            foreach (var source in sources)
            {
                if (source == null)
                {
                    throw new ArgumentException("The list of sources holds a null entry.", nameof(sources));
                }

                List<Type> loaded = LoadSource(source, skipped);
                types.AddRange(loaded);
                if (source.CoreTest != null)
                {
                    foreach (var type in loaded)
                    {
                        coreByType[type] = source.CoreTest(type);
                    }
                }
            }

            Func<Type, bool> isCore = type => coreByType.TryGetValue(type, out var core) ? core : ProcessTypeSource.IsCoreType(type);
            return new ProcessTypeRegistry(types, skipped, tolerant, isCore);
        }

        private static List<Type> LoadSource(ProcessTypeSource source, List<ProcessTypeRegistrySkippedSource> skipped)
        {
            List<Type> loaded;
            string reason = null;
            try
            {
                // ToList forces a lazy enumeration to run inside the try, so its failure is caught here too.
                loaded = (source.LoadTypes() ?? Enumerable.Empty<Type>()).ToList();
            }
            catch (ReflectionTypeLoadException exception)
            {
                loaded = (exception.Types ?? new Type[0]).Where(type => type != null).ToList();
                reason = DescribeLoaderFailure(exception);
            }
            catch (Exception exception)
            {
                loaded = new List<Type>();
                reason = $"{exception.GetType().Name}: {exception.Message}";
            }

            if (reason != null)
            {
                skipped.Add(new ProcessTypeRegistrySkippedSource(source.Name, reason));
            }

            return loaded;
        }

        private static string DescribeLoaderFailure(ReflectionTypeLoadException exception)
        {
            var messages = (exception.LoaderExceptions ?? new Exception[0])
                .Where(inner => inner != null)
                .Select(inner => inner.Message)
                .Distinct()
                .ToList();

            return messages.Count > 0
                ? "Some types could not be loaded: " + string.Join("; ", messages)
                : exception.Message;
        }

        /// <summary>
        /// Records a problem and blames each carrier type (the type that carries the attribute, or the open generic definition). A tolerant
        /// build leaves every blamed type out.
        /// </summary>
        private static void AddError(List<ProcessTypeRegistryError> errors, Dictionary<Type, List<ProcessTypeRegistryError>> blame,
            ProcessTypeRegistryError error, IEnumerable<Type> carriers)
        {
            errors.Add(error);
            error.LeftOutTypes = carriers.Distinct().ToList().AsReadOnly();
            foreach (var carrier in error.LeftOutTypes)
            {
                if (!blame.TryGetValue(carrier, out var list))
                {
                    list = new List<ProcessTypeRegistryError>();
                    blame.Add(carrier, list);
                }

                list.Add(error);
            }
        }

        /// <summary>
        /// Indexes the problems by key: a problem that names the key, and every problem of a type that carries an entry with the key. A key with no
        /// problem has no entry.
        /// </summary>
        private static Dictionary<string, List<ProcessTypeRegistryError>> ProblemsByKey(List<ProcessTypeRegistryError> errors, List<Entry> entries,
            Dictionary<Type, List<ProcessTypeRegistryError>> blame)
        {
            var byKey = new Dictionary<string, List<ProcessTypeRegistryError>>(StringComparer.Ordinal);
            void Add(string key, ProcessTypeRegistryError error)
            {
                if (!byKey.TryGetValue(key, out var list))
                {
                    list = new List<ProcessTypeRegistryError>();
                    byKey.Add(key, list);
                }

                if (!list.Contains(error))
                {
                    list.Add(error);
                }
            }

            foreach (var error in errors.Where(error => error.Key != null))
            {
                Add(error.Key, error);
            }

            foreach (var entry in entries)
            {
                if (blame.TryGetValue(entry.Attributed, out var carrierErrors))
                {
                    foreach (var error in carrierErrors)
                    {
                        Add(entry.Key, error);
                    }
                }
            }

            return byKey;
        }

        private static void Examine(Type type, List<ProcessTypeRegistryError> errors, Dictionary<Type, List<ProcessTypeRegistryError>> blame,
            List<Entry> entries)
        {
            ProcessTypeKeyAttribute[] attributes;
            try
            {
                attributes = (ProcessTypeKeyAttribute[])type.GetCustomAttributes(typeof(ProcessTypeKeyAttribute), false);
            }
            catch (Exception exception)
            {
                var inner = Unwrap(exception);
                AddError(errors, blame, new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.UnreadableAttribute, null, new[] { type },
                    $"The type key attributes of {Describe(type)} cannot be read: {inner.Message}"), new[] { type });
                return;
            }

            if (attributes.Length == 0)
            {
                return;
            }

            if (type.IsAbstract)
            {
                AddError(errors, blame, new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.AbstractType, null, new[] { type },
                    $"{Describe(type)} is abstract or an interface and cannot carry type keys ({QuotedKeys(attributes.Select(a => a.Key))})."),
                    new[] { type });
            }

            // An open generic has type parameters left in it, including a nested type inside a generic type.
            bool open = type.ContainsGenericParameters;
            foreach (var attribute in attributes)
            {
                var key = attribute.Key;
                var closed = attribute.ClosedType;

                if (!attribute.IsWellFormed)
                {
                    AddError(errors, blame, new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.MalformedKey, key, new[] { type },
                        $"{Describe(type)} carries the malformed type key {QuotedKey(key)}. A type key has the form [Tag]Segment.Segment (spec section 11.1)."),
                        new[] { type });
                }
                else if (!open)
                {
                    if (closed != null)
                    {
                        AddError(errors, blame, new ProcessTypeRegistryError(
                            ProcessTypeRegistryErrorKind.ClosedTypeOnNonGeneric, key, new[] { type, closed },
                            $"{Describe(type)} is not an open generic, so its key '{key}' must not name a closed type ({Describe(closed)})."),
                            new[] { type });
                    }
                    else
                    {
                        entries.Add(new Entry(key, type, type));
                    }
                }
                else if (closed == null)
                {
                    AddError(errors, blame, new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.OpenGenericWithoutClosedType, key, new[] { type },
                        $"{Describe(type)} is an open generic, so its key '{key}' needs a closedType."), new[] { type });
                }
                else if (!IsClosingOf(closed, type))
                {
                    AddError(errors, blame, new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.ClosedTypeNotClosing, key, new[] { type, closed },
                        $"{Describe(closed)} is not a closing of {Describe(type)} (key '{key}')."), new[] { type });
                }
                else
                {
                    entries.Add(new Entry(key, closed, type));
                }
            }
        }

        /// <summary>
        /// Reports every key that more than one type declares. Plan W48a: when exactly one holder is a core type and the others are not, the core
        /// holder keeps the key and only the others are left out. Otherwise (two core holders, or only non-core holders) every holder is left out.
        /// </summary>
        private static void CheckDuplicateKeys(List<Entry> entries, List<ProcessTypeRegistryError> errors,
            Dictionary<Type, List<ProcessTypeRegistryError>> blame, Func<Type, bool> isCore)
        {
            var groups = entries.GroupBy(entry => entry.Key, StringComparer.Ordinal).Where(group => group.Count() > 1).ToList();
            var holdersOf = groups.Select(group => group.Select(entry => entry.Attributed).Distinct().ToList()).ToList();

            // A core type keeps a key only while it is sound: a core type with any other problem is out whole (plan W48b), so it cannot keep the key.
            // The faults known so far are the attribute faults and the types with two keys; the duplicates are decided against them.
            var faulty = new HashSet<Type>(blame.Keys);
            foreach (var type in TypesWithTwoKeys(entries))
            {
                faulty.Add(type);
            }

            // A group without a keeper leaves out its core holders, which can make an earlier keeper faulty. The decision repeats until nothing changes.
            bool grew;
            do
            {
                grew = false;
                for (int i = 0; i < groups.Count; i++)
                {
                    if (KeeperOf(holdersOf[i], isCore, faulty) != null)
                    {
                        continue;
                    }

                    foreach (var holder in holdersOf[i].Where(isCore))
                    {
                        grew |= faulty.Add(holder);
                    }
                }
            }
            while (grew);

            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                var holders = holdersOf[i];
                var types = group.SelectMany(entry => new[] { entry.Target, entry.Attributed }).Distinct().ToList();
                var keeper = KeeperOf(holders, isCore, faulty);
                if (keeper != null)
                {
                    var others = holders.Where(holder => holder != keeper).ToList();
                    AddError(errors, blame, new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.DuplicateKey, group.Key, types,
                        $"Type key '{group.Key}' is declared {group.Count()} times, by {Describe(keeper)} (a core type, which keeps the key "
                        + $"in a tolerant registry) and by {SortedNames(others)}."),
                        others);
                    continue;
                }

                AddError(errors, blame, new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.DuplicateKey, group.Key, types,
                    $"Type key '{group.Key}' is declared {group.Count()} times, by {SortedNames(holders)}. None of them keeps the key."),
                    holders);
            }
        }

        /// <summary>
        /// The holder that keeps a duplicated key (plan W48a), or null. A keeper exists when the group has more than one holder, exactly one of
        /// them is a core type, and that core type is sound. The other holders are then not core.
        /// </summary>
        private static Type KeeperOf(List<Type> holders, Func<Type, bool> isCore, HashSet<Type> faulty)
        {
            var coreHolders = holders.Where(holder => isCore(holder)).ToList();
            if (holders.Count > 1 && coreHolders.Count == 1 && !faulty.Contains(coreHolders[0]))
            {
                return coreHolders[0];
            }

            return null;
        }

        /// <summary>
        /// The attributed types of the types that declare two different keys (the blame of <see cref="CheckKeysPerType"/>).
        /// </summary>
        private static IEnumerable<Type> TypesWithTwoKeys(List<Entry> entries)
        {
            return entries.GroupBy(entry => entry.Target)
                .Where(group => group.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() > 1)
                .SelectMany(group => group.Select(entry => entry.Attributed))
                .ToList();
        }

        /// <summary>
        /// The names of the types in a stable order, so a report does not depend on the order the types were examined.
        /// </summary>
        private static string SortedNames(IEnumerable<Type> types)
        {
            return string.Join(", ", types.Select(Describe).OrderBy(name => name, StringComparer.Ordinal));
        }

        private static void CheckKeysPerType(List<Entry> entries, List<ProcessTypeRegistryError> errors,
            Dictionary<Type, List<ProcessTypeRegistryError>> blame)
        {
            var groups = entries.GroupBy(entry => entry.Target)
                .Where(group => group.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() > 1);
            foreach (var group in groups)
            {
                var keys = group.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).ToList();
                var types = group.SelectMany(entry => new[] { entry.Target, entry.Attributed }).Distinct().ToList();
                AddError(errors, blame, new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.TwoKeysForOneType, null, types,
                    $"{Describe(group.Key)} has {keys.Count} type keys ({QuotedKeys(keys)}); it needs exactly one."),
                    group.Select(entry => entry.Attributed));
            }
        }

        private static bool IsClosingOf(Type closed, Type open)
        {
            return !closed.ContainsGenericParameters && closed.IsGenericType && closed.GetGenericTypeDefinition() == open;
        }

        private static Exception Unwrap(Exception exception)
        {
            while (exception is TargetInvocationException && exception.InnerException != null)
            {
                exception = exception.InnerException;
            }

            return exception;
        }

        private static string Describe(Type type)
        {
            return type.ToString();
        }

        private static string QuotedKey(string key)
        {
            return key == null ? "<null>" : $"'{key}'";
        }

        private static string QuotedKeys(IEnumerable<string> keys)
        {
            return string.Join(", ", keys.Select(QuotedKey));
        }

        /// <summary>
        /// One key with the type that answers it (the closed type) and the type that carries the attribute (the open generic, or the type).
        /// </summary>
        private sealed class Entry
        {
            public Entry(string key, Type target, Type attributed)
            {
                Key = key;
                Target = target;
                Attributed = attributed;
            }

            public string Key { get; }

            public Type Target { get; }

            public Type Attributed { get; }
        }
    }
}
