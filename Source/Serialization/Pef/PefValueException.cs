using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The reasons a parameter value cannot be converted (spec section 11.3, decision R18). A mapper catches it and names the member
    /// by <see cref="Path"/>.
    /// </summary>
    internal enum PefValueErrorKind
    {
        /// <summary>A number is NaN or infinite. The save is refused (spec 13.2 NotFinite).</summary>
        NotFinite,

        /// <summary>The node has another kind or shape than the type needs, or a number is out of the type's range.</summary>
        WrongKind,

        /// <summary>An enum name is not a name of the enum.</summary>
        UnknownName,

        /// <summary>A type key is not in the registry, or names a type the declared type does not accept.</summary>
        UnknownType,

        /// <summary>A polymorphic value has no type key, or its type has no key in the registry.</summary>
        NoTypeKey,

        /// <summary>An entity GUID names no entity that the lookup holds.</summary>
        UnknownEntity,

        /// <summary>A resource cannot be located as a project file, or a Path cannot be resolved to a resource.</summary>
        UnknownResource,

        /// <summary>No converter takes the declared type, or the object mapper is missing.</summary>
        Unsupported
    }

    /// <summary>
    /// Raised when a parameter value cannot be converted. It names the kind and the member path, so the mapper can refuse the save or
    /// turn the behaviour into a placeholder.
    /// </summary>
    internal sealed class PefValueException : Exception
    {
        /// <summary>
        /// Creates the exception.
        /// </summary>
        /// <param name="kind">The reason.</param>
        /// <param name="path">The member path, or null for the root value.</param>
        /// <param name="detail">A description of the problem.</param>
        public PefValueException(PefValueErrorKind kind, string path, string detail)
            : base(kind + " at " + (string.IsNullOrEmpty(path) ? "(value)" : path) + ": " + detail)
        {
            Kind = kind;
            Path = path;
            Detail = detail;
        }

        /// <summary>
        /// The reason.
        /// </summary>
        public PefValueErrorKind Kind { get; }

        /// <summary>
        /// The member path, or null for the root value.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// The description without the kind and the path.
        /// </summary>
        public string Detail { get; }
    }
}
