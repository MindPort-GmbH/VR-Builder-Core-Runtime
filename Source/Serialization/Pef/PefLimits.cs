namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Limits of the pef text format: the reader and the writer refuse input and output beyond them.
    /// </summary>
    internal static class PefLimits
    {
        /// <summary>
        /// Largest file the reader parses, counted in UTF-8 bytes, and the largest text the writer returns (spec section 17, W1).
        /// </summary>
        public const long MaxFileBytes = 64L * 1024 * 1024;

        /// <summary>
        /// Deepest nesting of collections. The root collection is level 1 (spec section 17, W1).
        /// </summary>
        public const int MaxDepth = 128;

        /// <summary>
        /// Longest mapping key that is written or read as an implicit key, counted in UTF-16 code units of its text
        /// including quotes. The YAML one-line limit (W3). The explicit <c>? key</c> form has no such limit.
        /// </summary>
        public const int MaxImplicitKeyLength = 1024;
    }
}
