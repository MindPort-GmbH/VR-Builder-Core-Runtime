using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A chapter (spec section 7.2): of the process, or a sub-chapter owned by a behaviour (section 8.5).
    /// </summary>
    internal sealed class PefChapter : PefEntity
    {
        private string name = string.Empty;

        /// <summary>
        /// Creates the chapter with its GUID.
        /// </summary>
        public PefChapter(Guid guid) : base(guid)
        {
        }

        /// <summary>
        /// The chapter name. Always written; a null value is stored as "".
        /// </summary>
        public string Name
        {
            get => name;
            set => name = value ?? string.Empty;
        }

        /// <summary>
        /// The step the chapter starts with, or null. A chapter without a start step ends as soon as it starts.
        /// </summary>
        public Guid? StartStep { get; set; }

        /// <summary>
        /// The steps of the chapter, in order.
        /// </summary>
        public List<PefStep> Steps { get; } = new List<PefStep>();

        /// <inheritdoc />
        internal override IReadOnlyList<IList> ChildLists => new IList[] { Steps };

        /// <inheritdoc />
        internal override PefEntity CopyWithoutChildren()
        {
            return new PefChapter(Guid) { Name = Name, StartStep = StartStep };
        }
    }
}
