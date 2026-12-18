using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A condition (spec section 7.2). It is a child of a transition and has no children.
    /// </summary>
    internal sealed class PefCondition : PefEntity
    {
        private string name = string.Empty;
        private string type = string.Empty;
        private PefNode parameters = PefNode.Mapping();

        /// <summary>
        /// Creates the condition with its GUID.
        /// </summary>
        public PefCondition(Guid guid) : base(guid)
        {
        }

        /// <summary>
        /// The full type key (section 11.1). A null value is stored as "".
        /// </summary>
        public string Type
        {
            get => type;
            set => type = value ?? string.Empty;
        }

        /// <summary>
        /// The condition name. Always written, so an absent name is "". A null value is stored as "".
        /// </summary>
        public string Name
        {
            get => name;
            set => name = value ?? string.Empty;
        }

        /// <summary>
        /// The parameters, as an ordered mapping (see <see cref="PefBehavior.Params"/>). Never null; always a mapping.
        /// </summary>
        /// <exception cref="ArgumentNullException">The value is null.</exception>
        /// <exception cref="ArgumentException">The value is not a mapping.</exception>
        public PefNode Params
        {
            get => parameters;
            set => parameters = PefParameters.RequireMapping(value);
        }

        /// <inheritdoc />
        internal override IReadOnlyList<IList> ChildLists => Array.Empty<IList>();

        /// <inheritdoc />
        internal override PefEntity CopyWithoutChildren()
        {
            return new PefCondition(Guid) { Type = Type, Name = Name, Params = PefNodeCopy.Clone(Params) };
        }
    }
}
