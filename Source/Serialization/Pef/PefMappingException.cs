using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The kinds of refused mapping from a process to a pef document (plan task 3.4).
    /// </summary>
    public enum PefMappingErrorKind
    {
        /// <summary>
        /// A <c>[ProcessParameter]</c> holds a name that is not a valid parameter name (spec 11.3). Plan W32: the save is refused and the member is named.
        /// </summary>
        MalformedParameter,

        /// <summary>
        /// Two parameters of one type have the same name.
        /// </summary>
        DuplicateParameter,

        /// <summary>
        /// A value of a parameter cannot be written in the pef form (for example a value whose type has no converter).
        /// </summary>
        UnsupportedValue,

        /// <summary>
        /// The containment of the process is a cycle: an entity is its own ancestor (for example a chapter that an ExecuteChapter of one of its own
        /// steps runs). Containment is a tree (spec 4.2, 8.2). The names of the entities on the ring are in the message.
        /// </summary>
        ContainmentCycle,

        /// <summary>
        /// One entity is contained twice: two behaviours own the same chapter, or the same behaviour is listed twice (spec 4.2). The names of both
        /// owners are in the message.
        /// </summary>
        SharedEntity
    }

    /// <summary>
    /// A save was refused by the process mapping: the named member cannot be written. Nothing is written when it is thrown.
    /// </summary>
    public sealed class PefMappingException : Exception
    {
        /// <summary>
        /// Creates the exception.
        /// </summary>
        /// <param name="kind">The kind of refusal.</param>
        /// <param name="member">The member, as <c>Type.Member</c>, for example <c>MyBehavior.EntityData.Speed</c>.</param>
        /// <param name="detail">What is wrong.</param>
        public PefMappingException(PefMappingErrorKind kind, string member, string detail)
            : base("The process cannot be saved: " + member + " " + detail + " Nothing was written.")
        {
            Kind = kind;
            Member = member;
            Detail = detail;
        }

        /// <summary>
        /// What is wrong with the member, without the member's name.
        /// </summary>
        public string Detail { get; }

        /// <summary>
        /// The kind of refusal.
        /// </summary>
        public PefMappingErrorKind Kind { get; }

        /// <summary>
        /// The member that cannot be written, as <c>Type.Member</c>.
        /// </summary>
        public string Member { get; }
    }
}
