namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A source whose types could not be read completely. It is not an error (plan W32b). The loadable types of the source are still
    /// used, and this record gives the reason so a caller can show it.
    /// </summary>
    public sealed class ProcessTypeRegistrySkippedSource
    {
        internal ProcessTypeRegistrySkippedSource(string name, string reason)
        {
            Name = name;
            Reason = reason;
        }

        /// <summary>
        /// The name of the source, for example the full name of the assembly.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Why the types could not be read completely.
        /// </summary>
        public string Reason { get; }
    }
}
