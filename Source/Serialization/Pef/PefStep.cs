using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A step (spec section 7.2). Its children are its behaviours, then its transitions.
    /// </summary>
    internal sealed class PefStep : PefEntity
    {
        private string name = string.Empty;

        /// <summary>
        /// Creates the step with its GUID.
        /// </summary>
        public PefStep(Guid guid) : base(guid)
        {
        }

        /// <summary>
        /// The step name. Always written; a null value is stored as "".
        /// </summary>
        public string Name
        {
            get => name;
            set => name = value ?? string.Empty;
        }

        /// <summary>
        /// The step kind (section 10.3), or null for a plain step (the key is absent). A kind that is not known is kept as written.
        /// </summary>
        public string Kind { get; set; }

        /// <summary>
        /// The author's note on the step, or null when the key is absent. A present but empty value is "" and is written as absent.
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// The unlock entries of the step (section 10.4), in order. Empty when absent.
        /// </summary>
        public List<PefUnlockEntry> Unlock { get; } = new List<PefUnlockEntry>();

        /// <summary>
        /// The behaviours of the step, in order.
        /// </summary>
        public List<PefBehavior> Behaviors { get; } = new List<PefBehavior>();

        /// <summary>
        /// The transitions of the step, in order.
        /// </summary>
        public List<PefTransition> Transitions { get; } = new List<PefTransition>();

        /// <inheritdoc />
        internal override IReadOnlyList<IList> ChildLists => new IList[] { Behaviors, Transitions };

        /// <inheritdoc />
        internal override PefEntity CopyWithoutChildren()
        {
            var copy = new PefStep(Guid) { Name = Name, Kind = Kind, Description = Description };
            foreach (var entry in Unlock)
            {
                if (entry == null)
                {
                    throw new InvalidOperationException("A null entry is in the unlock list of step " + Guid.ToString("D") + ".");
                }

                copy.Unlock.Add(entry.Clone());
            }

            return copy;
        }
    }
}
