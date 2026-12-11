using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The process (spec section 7.2). It is the root of the tree and has no parent.
    /// </summary>
    internal sealed class PefProcess : PefEntity
    {
        private string name = string.Empty;

        /// <summary>
        /// Creates the process with its GUID.
        /// </summary>
        public PefProcess(Guid guid) : base(guid)
        {
        }

        /// <summary>
        /// The process name. Always written; a null value is stored as "".
        /// </summary>
        public string Name
        {
            get => name;
            set => name = value ?? string.Empty;
        }

        /// <summary>
        /// The chapter the process starts with, or null to start with the first chapter of <see cref="Chapters"/>.
        /// </summary>
        public Guid? StartChapter { get; set; }

        /// <summary>
        /// The name of the string table the process's localised text resolves against, or null when the key is absent.
        /// A present but empty value is "" and is kept apart from null.
        /// </summary>
        public string LocalizationTable { get; set; }

        /// <summary>
        /// The chapters of the process, in order.
        /// </summary>
        public List<PefChapter> Chapters { get; } = new List<PefChapter>();

        /// <inheritdoc />
        internal override IReadOnlyList<IList> ChildLists => new IList[] { Chapters };

        /// <inheritdoc />
        internal override PefEntity CopyWithoutChildren()
        {
            return new PefProcess(Guid) { Name = Name, StartChapter = StartChapter, LocalizationTable = LocalizationTable };
        }
    }
}
