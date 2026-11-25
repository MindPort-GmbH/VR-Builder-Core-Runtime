namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The role of a mechanics file in a process (spec section 9): the root that a process is opened by, or a part it lists.
    /// Both have the same format; only the root may hold <c>parts</c>, and only a root may include the process (section 9.3).
    /// </summary>
    internal enum PefFileRole
    {
        /// <summary>The root mechanics file.</summary>
        Root,

        /// <summary>A part listed in the root's <c>parts</c>.</summary>
        Part
    }
}
