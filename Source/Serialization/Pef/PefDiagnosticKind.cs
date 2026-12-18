namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The diagnostics of spec section 15. The names are stable identifiers: tests and tools match on them, not on the message text.
    /// The 25 errors come first, then the 5 warnings. Use <see cref="PefDiagnosticKindExtensions.IsError"/> and
    /// <see cref="PefDiagnosticKindExtensions.IsWarning"/> to tell them apart.
    /// </summary>
    internal enum PefDiagnosticKind
    {
        Syntax,
        WrongFormat,
        UnsupportedVersion,
        NoProcess,
        PartUnreadable,
        Missing,
        WrongType,
        BadGuid,
        BadSlug,
        SlugAndId,
        SlugNotInTable,
        UnusedTableEntry,
        DuplicateSlug,
        GuidInTableTwice,
        DuplicateId,
        Dangling,
        WrongTarget,
        NotADefinition,
        IncludedTwice,
        Cycle,
        SecondProcess,
        DuplicatePart,
        RootKeyInPart,
        PartUnwritable,
        NotFinite,

        UnknownKey,
        Unreferenced,
        StaleLayoutEntry,
        DuplicateLayoutEntry,
        LayoutCollision
    }

    /// <summary>
    /// Tells errors from warnings for <see cref="PefDiagnosticKind"/>.
    /// </summary>
    internal static class PefDiagnosticKindExtensions
    {
        /// <summary>
        /// True for the 25 errors of spec section 15.
        /// </summary>
        public static bool IsError(this PefDiagnosticKind kind)
        {
            return !kind.IsWarning();
        }

        /// <summary>
        /// True for the 5 warnings of spec section 15. Warnings never stop a reader.
        /// </summary>
        public static bool IsWarning(this PefDiagnosticKind kind)
        {
            switch (kind)
            {
                case PefDiagnosticKind.UnknownKey:
                case PefDiagnosticKind.Unreferenced:
                case PefDiagnosticKind.StaleLayoutEntry:
                case PefDiagnosticKind.DuplicateLayoutEntry:
                case PefDiagnosticKind.LayoutCollision:
                    return true;
                default:
                    return false;
            }
        }
    }
}
