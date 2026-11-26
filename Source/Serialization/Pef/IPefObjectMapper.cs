using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Maps the members of a complex value (a class with parameters, such as <c>SubChapter</c> or a selectable value) to a mapping and back.
    /// The value converters call it for every value that is not a plain type. Which members exist and in which order is decided by the
    /// implementation (plan task 3.4); the converters only add the <c>Type</c> key for polymorphic values.
    /// </summary>
    internal interface IPefObjectMapper
    {
        /// <summary>
        /// Writes the members of an instance as a mapping, one entry per member. Each member value is converted with
        /// <see cref="PefValueContext.ToNode"/>, and a member that converts to null is left out. The mapping never holds a
        /// <c>Type</c> key; that key is added by the converter.
        /// </summary>
        /// <param name="value">The instance, not null.</param>
        /// <param name="type">The runtime type of the instance.</param>
        /// <param name="path">The path of the value.</param>
        /// <param name="context">The conversion context.</param>
        PefNode ToMembers(object value, Type type, string path, PefValueContext context);

        /// <summary>
        /// Creates an instance of exactly <paramref name="type"/> from its members. The mapping holds no <c>Type</c> key.
        /// </summary>
        /// <param name="members">The members, a mapping.</param>
        /// <param name="type">The type to create.</param>
        /// <param name="path">The path of the value.</param>
        /// <param name="context">The conversion context.</param>
        object FromMembers(PefNode members, Type type, string path, PefValueContext context);
    }
}
