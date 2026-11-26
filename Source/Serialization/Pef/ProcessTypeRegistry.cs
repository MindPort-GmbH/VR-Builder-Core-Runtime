using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Maps type keys (spec section 11.1) to the closed types that answer them, and back. The registry is built once from a set of types,
    /// reading their <see cref="ProcessTypeKeyAttribute"/>s. It is immutable after construction, so lookups may run on several threads.
    /// Keys are compared exactly (ordinal, case-sensitive).
    /// </summary>
    /// <remarks>
    /// A build that finds any key problem refuses: the constructor throws a <see cref="ProcessTypeRegistryException"/> that holds every
    /// problem found, with each offending type named. No registry with a missing or ambiguous entry is created, so a strict writer
    /// never writes a key that resolves to the wrong type (plan W12). A source whose types cannot be read completely is not an error
    /// (plan W32b): it is listed in <see cref="SkippedSources"/> with the reason.
    /// </remarks>
    public sealed class ProcessTypeRegistry
    {
        private readonly Dictionary<string, Type> typesByKey;
        private readonly Dictionary<Type, string> keysByType;

        /// <summary>
        /// Builds the registry from the given types. Types without a <see cref="ProcessTypeKeyAttribute"/> are ignored.
        /// </summary>
        /// <param name="types">The candidate types. A type that appears twice is examined once.</param>
        /// <exception cref="ArgumentNullException"><paramref name="types"/> is null.</exception>
        /// <exception cref="ArgumentException">The list holds a null entry.</exception>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found. <see cref="ProcessTypeRegistryException.Errors"/> lists all of them.</exception>
        public ProcessTypeRegistry(IEnumerable<Type> types)
            : this(types, null)
        {
        }

        private ProcessTypeRegistry(IEnumerable<Type> types, IEnumerable<ProcessTypeRegistrySkippedSource> skipped)
        {
            if (types == null)
            {
                throw new ArgumentNullException(nameof(types));
            }

            var errors = new List<ProcessTypeRegistryError>();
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
                    Examine(type, errors, entries);
                }
            }

            CheckDuplicateKeys(entries, errors);
            CheckKeysPerType(entries, errors);

            if (errors.Count > 0)
            {
                throw new ProcessTypeRegistryException(errors);
            }

            typesByKey = new Dictionary<string, Type>(StringComparer.Ordinal);
            keysByType = new Dictionary<Type, string>();
            foreach (var entry in entries)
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
        /// The sources whose types could not be read completely, with the reason. Their loadable types are still in the registry.
        /// Empty when every source loaded completely.
        /// </summary>
        public IReadOnlyList<ProcessTypeRegistrySkippedSource> SkippedSources { get; }

        /// <summary>
        /// Builds a registry from the types of the given sources. A source that fails to load is listed in <see cref="SkippedSources"/>
        /// with the reason; its loadable types (a <see cref="ReflectionTypeLoadException"/> keeps them) are still used.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="sources"/> is null.</exception>
        /// <exception cref="ArgumentException">The list holds a null entry.</exception>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found.</exception>
        public static ProcessTypeRegistry FromTypeSources(IEnumerable<ProcessTypeSource> sources)
        {
            if (sources == null)
            {
                throw new ArgumentNullException(nameof(sources));
            }

            var types = new List<Type>();
            var skipped = new List<ProcessTypeRegistrySkippedSource>();
            foreach (var source in sources)
            {
                if (source == null)
                {
                    throw new ArgumentException("The list of sources holds a null entry.", nameof(sources));
                }

                types.AddRange(LoadSource(source, skipped));
            }

            return new ProcessTypeRegistry(types, skipped);
        }

        /// <summary>
        /// Builds a registry from every type of the given assemblies. See <see cref="FromTypeSources"/>.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="assemblies"/> or one of its entries is null.</exception>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found.</exception>
        public static ProcessTypeRegistry FromAssemblies(IEnumerable<Assembly> assemblies)
        {
            if (assemblies == null)
            {
                throw new ArgumentNullException(nameof(assemblies));
            }

            return FromTypeSources(assemblies.Select(ProcessTypeSource.FromAssembly).ToList());
        }

        /// <summary>
        /// Builds a registry from every type of the assemblies loaded in the current application domain.
        /// Call once and keep the result.
        /// </summary>
        /// <exception cref="ProcessTypeRegistryException">Any type key problem was found.</exception>
        public static ProcessTypeRegistry FromLoadedAssemblies()
        {
            return FromAssemblies(AppDomain.CurrentDomain.GetAssemblies());
        }

        /// <summary>
        /// Finds the closed type that answers a key.
        /// </summary>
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
        /// The keyed types whose full name, without assembly, is the given name (plan B5). Several types of one name are possible in
        /// different assemblies; the caller decides what that means.
        /// </summary>
        /// <param name="fullName">A type's full name without its assembly.</param>
        internal IReadOnlyList<Type> KeyedTypesNamed(string fullName)
        {
            return keysByType.Keys.Where(type => type.FullName == fullName).ToList().AsReadOnly();
        }

        private static IEnumerable<Type> LoadSource(ProcessTypeSource source, List<ProcessTypeRegistrySkippedSource> skipped)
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

        private static void Examine(Type type, List<ProcessTypeRegistryError> errors, List<Entry> entries)
        {
            ProcessTypeKeyAttribute[] attributes;
            try
            {
                attributes = (ProcessTypeKeyAttribute[])type.GetCustomAttributes(typeof(ProcessTypeKeyAttribute), false);
            }
            catch (Exception exception)
            {
                var inner = Unwrap(exception);
                errors.Add(new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.UnreadableAttribute, null, new[] { type },
                    $"The type key attributes of {Describe(type)} cannot be read: {inner.Message}"));
                return;
            }

            if (attributes.Length == 0)
            {
                return;
            }

            if (type.IsAbstract)
            {
                errors.Add(new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.AbstractType, null, new[] { type },
                    $"{Describe(type)} is abstract or an interface and cannot carry type keys ({QuotedKeys(attributes.Select(a => a.Key))})."));
            }

            // An open generic has type parameters left in it, including a nested type inside a generic type.
            bool open = type.ContainsGenericParameters;
            foreach (var attribute in attributes)
            {
                var key = attribute.Key;
                var closed = attribute.ClosedType;

                if (!attribute.IsWellFormed)
                {
                    errors.Add(new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.MalformedKey, key, new[] { type },
                        $"{Describe(type)} carries the malformed type key {QuotedKey(key)}. A type key has the form [Tag]Segment.Segment (spec section 11.1)."));
                }
                else if (!open)
                {
                    if (closed != null)
                    {
                        errors.Add(new ProcessTypeRegistryError(
                            ProcessTypeRegistryErrorKind.ClosedTypeOnNonGeneric, key, new[] { type, closed },
                            $"{Describe(type)} is not an open generic, so its key '{key}' must not name a closed type ({Describe(closed)})."));
                    }
                    else
                    {
                        entries.Add(new Entry(key, type, type));
                    }
                }
                else if (closed == null)
                {
                    errors.Add(new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.OpenGenericWithoutClosedType, key, new[] { type },
                        $"{Describe(type)} is an open generic, so its key '{key}' needs a closedType."));
                }
                else if (!IsClosingOf(closed, type))
                {
                    errors.Add(new ProcessTypeRegistryError(
                        ProcessTypeRegistryErrorKind.ClosedTypeNotClosing, key, new[] { type, closed },
                        $"{Describe(closed)} is not a closing of {Describe(type)} (key '{key}')."));
                }
                else
                {
                    entries.Add(new Entry(key, closed, type));
                }
            }
        }

        private static void CheckDuplicateKeys(List<Entry> entries, List<ProcessTypeRegistryError> errors)
        {
            var groups = entries.GroupBy(entry => entry.Key, StringComparer.Ordinal).Where(group => group.Count() > 1);
            foreach (var group in groups)
            {
                var types = group.SelectMany(entry => new[] { entry.Target, entry.Attributed }).Distinct().ToList();
                errors.Add(new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.DuplicateKey, group.Key, types,
                    $"Type key '{group.Key}' is declared {group.Count()} times, by {string.Join(", ", types.Select(Describe))}."));
            }
        }

        private static void CheckKeysPerType(List<Entry> entries, List<ProcessTypeRegistryError> errors)
        {
            var groups = entries.GroupBy(entry => entry.Target)
                .Where(group => group.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count() > 1);
            foreach (var group in groups)
            {
                var keys = group.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).ToList();
                var types = group.SelectMany(entry => new[] { entry.Target, entry.Attributed }).Distinct().ToList();
                errors.Add(new ProcessTypeRegistryError(
                    ProcessTypeRegistryErrorKind.TwoKeysForOneType, null, types,
                    $"{Describe(group.Key)} has {keys.Count} type keys ({QuotedKeys(keys)}); it needs exactly one."));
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
