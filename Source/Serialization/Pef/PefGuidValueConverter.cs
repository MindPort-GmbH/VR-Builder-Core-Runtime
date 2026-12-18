using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>Guid</c> to and from its text in the canonical lower-case form, with dashes.
    /// </summary>
    internal sealed class PefGuidValueConverter : PefValueConverter<Guid>
    {
        /// <inheritdoc />
        protected override PefNode ToNodeOf(Guid value, string path, PefValueContext context)
        {
            return PefNode.Text(value.ToString("D").ToLowerInvariant());
        }

        /// <inheritdoc />
        protected override Guid FromNodeOf(PefNode node, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Text, path, "a GUID as text");
            // Any form Guid.TryParse takes is accepted on read, as the entity and scene reference converters do. Writing is "D".
            if (!Guid.TryParse(node.AsText, out var id))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "'" + node.AsText + "' is not a GUID.");
            }

            return id;
        }
    }
}
