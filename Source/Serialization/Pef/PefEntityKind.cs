namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The six kinds of entity of a process (spec section 4.1).
    /// </summary>
    internal enum PefEntityKind
    {
        /// <summary>The process.</summary>
        Process,

        /// <summary>A chapter, of the process or a sub-chapter.</summary>
        Chapter,

        /// <summary>A step.</summary>
        Step,

        /// <summary>A transition.</summary>
        Transition,

        /// <summary>A behaviour.</summary>
        Behavior,

        /// <summary>A condition.</summary>
        Condition
    }
}
