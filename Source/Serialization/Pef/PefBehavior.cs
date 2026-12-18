using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A behaviour (spec section 7.2). Its children are its child behaviours, then its sub-chapters (section 8.5).
    /// </summary>
    internal sealed class PefBehavior : PefEntity
    {
        private string name = string.Empty;
        private string type = string.Empty;
        private PefNode parameters = PefNode.Mapping();

        /// <summary>
        /// Creates the behaviour with its GUID.
        /// </summary>
        public PefBehavior(Guid guid) : base(guid)
        {
        }

        /// <summary>
        /// The full type key (section 11.1), such as <c>[VRB]Behaviors.MoveObject</c>. A null value is stored as "".
        /// </summary>
        public string Type
        {
            get => type;
            set => type = value ?? string.Empty;
        }

        /// <summary>
        /// The behaviour name. Always written, so an absent name is "". A null value is stored as "".
        /// </summary>
        public string Name
        {
            get => name;
            set => name = value ?? string.Empty;
        }

        /// <summary>
        /// The parameters, as an ordered mapping. An entity reference is the target's lower-case GUID text (section 6.2).
        /// Never null, and always a mapping: an absent <c>params</c> is an empty mapping.
        /// </summary>
        /// <exception cref="ArgumentNullException">The value is null.</exception>
        /// <exception cref="ArgumentException">The value is not a mapping.</exception>
        public PefNode Params
        {
            get => parameters;
            set => parameters = PefParameters.RequireMapping(value);
        }

        /// <summary>
        /// The child behaviours, in order.
        /// </summary>
        public List<PefBehavior> Behaviors { get; } = new List<PefBehavior>();

        /// <summary>
        /// The sub-chapters this behaviour owns, in order (section 8.5).
        /// </summary>
        public List<PefChapter> Chapters { get; } = new List<PefChapter>();

        /// <inheritdoc />
        internal override IReadOnlyList<IList> ChildLists => new IList[] { Behaviors, Chapters };

        /// <inheritdoc />
        internal override PefEntity CopyWithoutChildren()
        {
            return new PefBehavior(Guid) { Type = Type, Name = Name, Params = PefNodeCopy.Clone(Params) };
        }
    }
}
