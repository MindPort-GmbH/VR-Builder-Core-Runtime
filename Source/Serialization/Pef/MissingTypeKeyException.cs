using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A save was refused because types of the process have no usable type key (plan task 3.4, "Refused save"; plan W47 for the types a tolerant
    /// registry left out). The exception lists every such type of the process, sorted by full name, so the author sees them all at once, and
    /// the key problem of each left-out type. Nothing is written when it is thrown.
    /// </summary>
    /// <remarks>
    /// The same exception covers both cases, rather than a second one: a caller that refuses a save or a fragment catches one type, and the
    /// message reads the same way in both. A type with a problem is a type without a usable key, so it belongs to this refusal.
    /// </remarks>
    public sealed class MissingTypeKeyException : Exception
    {
        /// <summary>
        /// Creates the exception for types without a key.
        /// </summary>
        /// <param name="types">The types without a key. Duplicates are removed.</param>
        /// <exception cref="ArgumentNullException"><paramref name="types"/> is null.</exception>
        public MissingTypeKeyException(IEnumerable<Type> types)
            : this(types, null as IEnumerable<ProcessTypeRegistryError>)
        {
        }

        /// <summary>
        /// Creates the exception for types without a usable key, some of which a tolerant registry left out because of a key problem.
        /// </summary>
        /// <param name="types">The refused types. Duplicates are removed.</param>
        /// <param name="problems">The problems of the refused types that a tolerant registry left out (the problems of
        /// <see cref="ProcessTypeRegistry.LeftOut"/> that concern them). A type that none of them leaves out has no key at all. Null means none.</param>
        /// <exception cref="ArgumentNullException"><paramref name="types"/> is null.</exception>
        public MissingTypeKeyException(IEnumerable<Type> types, IEnumerable<ProcessTypeRegistryError> problems)
            : base(Describe(
                types ?? throw new ArgumentNullException(nameof(types)),
                (problems ?? Enumerable.Empty<ProcessTypeRegistryError>()).Distinct().ToList().AsReadOnly()))
        {
            Types = types.Distinct().OrderBy(type => type.FullName, StringComparer.Ordinal).ToList().AsReadOnly();
            Problems = (problems ?? Enumerable.Empty<ProcessTypeRegistryError>()).Distinct().ToList().AsReadOnly();
        }

        /// <summary>
        /// The refused types, sorted by full name.
        /// </summary>
        public IReadOnlyList<Type> Types { get; }

        /// <summary>
        /// The key problems of the refused types, as a tolerant registry reported them. Empty when every refused type simply has no key.
        /// </summary>
        public IReadOnlyList<ProcessTypeRegistryError> Problems { get; }

        private static string Describe(IEnumerable<Type> types, IReadOnlyList<ProcessTypeRegistryError> problems)
        {
            var distinct = types.Distinct().ToList();
            // A type counts as left out only when a problem leaves it out (its carrier), not when a problem merely names it (plan 7.1 review e).
            var keyless = distinct
                .Where(type => !problems.Any(problem => problem.LeftOutTypes.Any(carrier => carrier == type
                    || (type.IsGenericType && carrier == type.GetGenericTypeDefinition()))))
                .Select(type => type.FullName)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            var text = new StringBuilder("The process cannot be saved: ");
            if (keyless.Count > 0)
            {
                text.Append("these types have no type key ([ProcessTypeKey]): ");
                text.Append(string.Join(", ", keyless));
                text.Append(". ");
            }

            if (problems.Count > 0)
            {
                text.Append("These types have a type key problem and are left out of the registry: ");
                text.Append(string.Join(" ", problems.Select(problem => problem.Message)));
                text.Append(" ");
            }

            text.Append("Nothing was written.");
            return text.ToString();
        }
    }
}
