using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One entry of a step's <c>unlock</c> list (spec section 10.4). It is not an entity and has no GUID.
    /// Both <c>objects</c> and <c>properties</c> are required by the reader (W11); the entry keeps them in the order it read them.
    /// Unknown format keys in an entry are not kept: they are dropped with UnknownKey (section 3.5). Unknown property type keys are kept.
    /// </summary>
    internal sealed class PefUnlockEntry
    {
        /// <summary>
        /// The scene references (section 6.3) as written: GUID text, or a path reference (section 6.4) before the engine assigns one.
        /// Kept as text because a runner must reject path references, not resolve them.
        /// </summary>
        public List<string> Objects { get; } = new List<string>();

        /// <summary>
        /// The lockable property type keys (section 11.1), in the order they were read.
        /// </summary>
        public List<string> Properties { get; } = new List<string>();

        /// <summary>
        /// A deep copy with the same order. Changing the copy does not change this entry.
        /// </summary>
        /// <exception cref="InvalidOperationException">An object or a property is null.</exception>
        public PefUnlockEntry Clone()
        {
            var copy = new PefUnlockEntry();
            foreach (var objectReference in Objects)
            {
                copy.Objects.Add(RequireText(objectReference, "objects"));
            }

            foreach (var property in Properties)
            {
                copy.Properties.Add(RequireText(property, "properties"));
            }

            return copy;
        }

        private static string RequireText(string text, string listName)
        {
            if (text == null)
            {
                throw new InvalidOperationException("A null entry is in the unlock entry's " + listName + " list.");
            }

            return text;
        }
    }
}
