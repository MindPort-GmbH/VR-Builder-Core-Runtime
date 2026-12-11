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
            LeftOutTypes = new List<Type>().AsReadOnly();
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

        /// <summary>
        /// The types this error actually leaves out of a tolerant registry: the carriers of the key or of the malformed attribute, and for a duplicate
        /// the holders that are not kept. Usually a subset of <see cref="Types"/>; a closed type named in <see cref="Types"/> is not in this list.
        /// Set for strict builds too, where the build throws with these errors instead of leaving the types out.
        /// </summary>
        internal IReadOnlyList<Type> LeftOutTypes { get; set; }

        /// <inheritdoc />
        public override string ToString()
        {
            return Message;
        }
    }
}
