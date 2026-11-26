using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One problem found while building a <see cref="ProcessTypeRegistry"/>. It names every type it concerns.
    /// </summary>
    public sealed class ProcessTypeRegistryError
    {
        internal ProcessTypeRegistryError(ProcessTypeRegistryErrorKind kind, string key, IReadOnlyList<Type> types, string message)
        {
            Kind = kind;
            Key = key;
            Types = types;
            Message = message;
        }

        /// <summary>
        /// What is wrong.
        /// </summary>
        public ProcessTypeRegistryErrorKind Kind { get; }

        /// <summary>
        /// The type key involved, or null when the error is not about one key.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// Every type the error names: the attributed type, and the closed type or the other type of a duplicate where relevant.
        /// </summary>
        public IReadOnlyList<Type> Types { get; }

        /// <summary>
        /// A readable line for this error.
        /// </summary>
        public string Message { get; }

        /// <inheritdoc />
        public override string ToString()
        {
            return Message;
        }
    }
}
