using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts one family of parameter values between C# and <see cref="PefNode"/> (spec section 11.3). A converter is chosen by the
    /// declared type of the member, never by the runtime type of the value. The path names the member for messages and errors, for
    /// example <c>Duration</c> or <c>Curve[1].In</c>. Converters work on values only; how members are enumerated is the mapper's job.
    /// </summary>
    internal interface IPefValueConverter
    {
        /// <summary>
        /// True when this converter handles values of the declared type.
        /// </summary>
        bool CanConvert(Type declaredType);

        /// <summary>
        /// Converts a non-null value. Returns null when the value is not representable and is therefore left out (spec 11.6).
        /// </summary>
        PefNode ToNode(object value, Type declaredType, string path, PefValueContext context);

        /// <summary>
        /// Converts a node back to a value of the declared type.
        /// </summary>
        object FromNode(PefNode node, Type declaredType, string path, PefValueContext context);
    }
}
