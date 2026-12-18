namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The state of a listed part (spec section 9.2, section 15 <c>PartUnreadable</c>, and W11).
    /// </summary>
    internal enum PefPartStatus
    {
        /// <summary>The part was read without any error.</summary>
        Loaded,

        /// <summary>
        /// The part is missing, cannot be read, or failed with any error: Syntax, WrongFormat and UnsupportedVersion included. It stays
        /// listed and unwritten, and counts as empty for the load only. Its file is left as it is.
        /// </summary>
        Unreadable,

        /// <summary>The name is not a plain file name in the root's folder. It stays listed and is not read (section 9.2).</summary>
        BadName
    }
}
