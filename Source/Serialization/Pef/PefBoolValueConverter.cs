namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>bool</c> to and from a boolean node (spec 11.3).
    /// </summary>
    internal sealed class PefBoolValueConverter : PefValueConverter<bool>
    {
        /// <inheritdoc />
        protected override PefNode ToNodeOf(bool value, string path, PefValueContext context)
        {
            return PefNode.Bool(value);
        }

        /// <inheritdoc />
        protected override bool FromNodeOf(PefNode node, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Boolean, path, "true or false");
            return node.AsBool;
        }
    }
}
