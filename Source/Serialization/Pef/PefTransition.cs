using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A transition (spec section 7.2). It has no name. Its children are its conditions.
    /// </summary>
    internal sealed class PefTransition : PefEntity
    {
        /// <summary>
        /// Creates the transition with its GUID.
        /// </summary>
        public PefTransition(Guid guid) : base(guid)
        {
        }

        /// <summary>
        /// The step the transition goes to, a step of the same chapter, or null for a transition that ends the chapter.
        /// </summary>
        public Guid? To { get; set; }

        /// <summary>
        /// The conditions of the transition, in order.
        /// </summary>
        public List<PefCondition> Conditions { get; } = new List<PefCondition>();

        /// <inheritdoc />
        internal override IReadOnlyList<IList> ChildLists => new IList[] { Conditions };

        /// <inheritdoc />
        internal override PefEntity CopyWithoutChildren()
        {
            return new PefTransition(Guid) { To = To };
        }
    }
}
