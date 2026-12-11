namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// How a pef process is read (spec section 14.2). A strict reader loads a process only when it has no error (runners, checkers).
    /// A lenient reader applies the recoveries of section 15 and hands over a valid model (editors).
    /// </summary>
    internal enum PefReadMode
    {
        /// <summary>Load only when there is no error.</summary>
        Strict,

        /// <summary>Load what can be loaded, applying the recoveries of section 15.</summary>
        Lenient
    }
}
