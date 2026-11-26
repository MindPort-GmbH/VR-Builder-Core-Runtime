using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A save was refused because types of the process have no type key (plan task 3.4, "Refused save"). The exception lists every such type of
    /// the process, sorted by full name, so the author sees them all at once. Nothing is written when it is thrown.
    /// </summary>
    public sealed class MissingTypeKeyException : Exception
    {
        /// <summary>
        /// Creates the exception.
        /// </summary>
        /// <param name="types">The types without a key. Duplicates are removed.</param>
        /// <exception cref="ArgumentNullException"><paramref name="types"/> is null.</exception>
        public MissingTypeKeyException(IEnumerable<Type> types)
            : base(Describe(types ?? throw new ArgumentNullException(nameof(types))))
        {
            Types = types.Distinct().OrderBy(type => type.FullName, StringComparer.Ordinal).ToList().AsReadOnly();
        }

        /// <summary>
        /// The types without a key, sorted by full name.
        /// </summary>
        public IReadOnlyList<Type> Types { get; }

        private static string Describe(IEnumerable<Type> types)
        {
            var names = types.Distinct().Select(type => type.FullName).OrderBy(name => name, StringComparer.Ordinal).ToList();
            var text = new StringBuilder("The process cannot be saved: these types have no type key ([ProcessTypeKey]): ");
            text.Append(string.Join(", ", names));
            text.Append(". Nothing was written.");
            return text.ToString();
        }
    }
}
