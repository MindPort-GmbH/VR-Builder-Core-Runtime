using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The reasons a pef writer refuses to write a value. No bytes are returned when one applies.
    /// </summary>
    internal enum PefWriteErrorKind
    {
        /// <summary>A float is NaN or infinite (spec section 13.2).</summary>
        NotFinite,

        /// <summary>
        /// A string holds a lone surrogate, U+FFFE or U+FFFF. These cannot be written and read back (W2).
        /// </summary>
        InvalidCharacter,

        /// <summary>The output would nest collections deeper than 128 levels (W1).</summary>
        TooDeep,

        /// <summary>The output would exceed 64 MiB of UTF-8 (W1).</summary>
        TooLarge,

        /// <summary>A mapping key is longer than the one-line limit of 1024 units (W3).</summary>
        KeyTooLong,

        /// <summary>The root of a pef file is not a mapping, so it cannot start at column 0.</summary>
        RootNotMapping,

        /// <summary>
        /// A root key cannot start a line at column 0: it would render as a document end marker "..." or start with U+FEFF.
        /// Appendix C is literal, so the key is refused rather than quoted.
        /// </summary>
        RootKeyNotRepresentable,

        /// <summary>The model has no process, so there is no root to write (section 15 <c>NoProcess</c>).</summary>
        NoProcess,

        /// <summary>Two entities of the model have the same GUID (requirement W16, section 15 <c>DuplicateId</c>).</summary>
        DuplicateId,

        /// <summary>Two entities of the model have the same stored slug (section 15 <c>DuplicateSlug</c>).</summary>
        DuplicateSlug,

        /// <summary>A stored slug does not match the grammar of section 5.2 (section 15 <c>BadSlug</c>).</summary>
        BadSlug,

        /// <summary>A link names no entity of the model (section 15 <c>Dangling</c>).</summary>
        Dangling,

        /// <summary>A link names an entity of the wrong kind or outside its allowed parent (section 15 <c>WrongTarget</c>).</summary>
        WrongTarget,

        /// <summary>
        /// A part cannot be written: its name is not a plain file name, it is listed twice or lists the root, or it is unreadable or has a
        /// bad name and entities are assigned to it (section 15 <c>PartUnwritable</c>, requirement W27g).
        /// </summary>
        PartUnwritable
    }

    /// <summary>
    /// Raised by the pef writer for a value it refuses to write.
    /// </summary>
    internal sealed class PefWriteException : Exception
    {
        /// <summary>
        /// Creates the exception.
        /// </summary>
        /// <param name="kind">The refusal reason.</param>
        /// <param name="message">A description that names the value or the limit.</param>
        public PefWriteException(PefWriteErrorKind kind, string message)
            : base(kind + ": " + message)
        {
            Kind = kind;
        }

        /// <summary>
        /// The refusal reason.
        /// </summary>
        public PefWriteErrorKind Kind { get; }
    }
}
