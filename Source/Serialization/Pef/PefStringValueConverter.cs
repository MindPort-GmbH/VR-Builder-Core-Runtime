namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>string</c> to and from a text node. The value is kept as held (decision W28a): the writer adds the quotes and the
    /// <c>@</c> doubling, and a string that looks like a GUID or a number stays text.
    /// </summary>
    internal sealed class PefStringValueConverter : PefValueConverter<string>
    {
        /// <inheritdoc />
        protected override PefNode ToNodeOf(string value, string path, PefValueContext context)
        {
            return PefNode.Text(value);
        }

        /// <inheritdoc />
        protected override string FromNodeOf(PefNode node, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Text, path, "text");
            return node.AsText;
        }
    }
}
