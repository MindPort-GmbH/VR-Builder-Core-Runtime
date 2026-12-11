using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Deep copies of <see cref="PefNode"/> trees. Keeps the flow flag and the source position.
    /// </summary>
    internal static class PefNodeCopy
    {
        /// <summary>
        /// Returns a deep copy of the node. Null gives null.
        /// </summary>
        public static PefNode Clone(PefNode node)
        {
            if (node == null)
            {
                return null;
            }

            PefNode copy;
            switch (node.Kind)
            {
                case PefNodeKind.Mapping:
                    copy = PefNode.Mapping();
                    foreach (var key in node.Keys)
                    {
                        node.TryGet(key, out var value);
                        copy.Add(key, Clone(value));
                    }

                    break;
                case PefNodeKind.Sequence:
                    copy = PefNode.Sequence();
                    foreach (var item in node.Items)
                    {
                        copy.Add(Clone(item));
                    }

                    break;
                case PefNodeKind.Text:
                    copy = PefNode.Text(node.AsText);
                    break;
                case PefNodeKind.Boolean:
                    copy = PefNode.Bool(node.AsBool);
                    break;
                case PefNodeKind.Integer:
                    copy = PefNode.Integer(node.AsInteger);
                    break;
                case PefNodeKind.Float:
                    copy = PefNode.Float(node.AsFloat);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(node), node.Kind, "Unknown pef node kind.");
            }

            copy.Flow = node.Flow;
            copy.Line = node.Line;
            copy.Column = node.Column;
            return copy;
        }
    }
}
