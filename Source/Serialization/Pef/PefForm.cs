namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// How an entity is written (spec section 8.1): in place in its parent's list, or as a definition in the top-level list of its kind.
    /// </summary>
    internal enum PefForm
    {
        /// <summary>The block sits in its parent's child list.</summary>
        InPlace,

        /// <summary>The block sits in the top-level list of its kind; an include places it.</summary>
        Definition
    }
}
