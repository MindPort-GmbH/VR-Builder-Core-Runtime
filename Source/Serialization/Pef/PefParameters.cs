using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Checks for the parameter maps of behaviours and conditions (spec section 11.3).
    /// </summary>
    internal static class PefParameters
    {
        /// <summary>
        /// Returns the node when it is a mapping.
        /// </summary>
        /// <exception cref="ArgumentNullException">The node is null.</exception>
        /// <exception cref="ArgumentException">The node is not a mapping.</exception>
        public static PefNode RequireMapping(PefNode node)
        {
            if (node == null)
            {
                throw new ArgumentNullException(nameof(node), "Parameters must be a mapping, not null.");
            }

            if (node.Kind != PefNodeKind.Mapping)
            {
                throw new ArgumentException("Parameters must be a mapping, not " + node.Kind + ".", nameof(node));
            }

            return node;
        }
    }
}
