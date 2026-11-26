namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The kinds of problem <see cref="ProcessTypeRegistry"/> reports when it is built.
    /// </summary>
    public enum ProcessTypeRegistryErrorKind
    {
        /// <summary>The attribute's key does not match the grammar of section 11.1 (the attribute refused it).</summary>
        MalformedKey,

        /// <summary>The attributes of a type could not be read, for a reason other than a malformed key.</summary>
        UnreadableAttribute,

        /// <summary>The type is abstract or an interface and carries a key.</summary>
        AbstractType,

        /// <summary>A closed type is given on a type that is not an open generic.</summary>
        ClosedTypeOnNonGeneric,

        /// <summary>An open generic type carries a key attribute without a closed type.</summary>
        OpenGenericWithoutClosedType,

        /// <summary>The closed type of an attribute is not a closing of the open generic type it is declared on.</summary>
        ClosedTypeNotClosing,

        /// <summary>The same key is declared more than once (on two types, or twice on one type).</summary>
        DuplicateKey,

        /// <summary>One type, or one closed type, carries two different keys.</summary>
        TwoKeysForOneType,
    }
}
