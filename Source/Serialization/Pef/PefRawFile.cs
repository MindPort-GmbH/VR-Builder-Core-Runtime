using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One mechanics file read on its own (spec sections 3, 5.3, 7, 8.2 and 15), before the files of a process are joined. Produced by
    /// <see cref="PefFileReader.Read"/>. It holds the file's diagnostics, its raw parts list, its process, its definition lists, its
    /// surviving <c>ids</c> entries and its raw entities. Nothing here checks uniqueness across files, resolves includes or links, or
    /// reads a parameter.
    ///
    /// A fatal file (a syntax error, or a header that fails) holds no content and is not lossy: the caller treats it as a part that
    /// counts as empty, or as a root that stops the read.
    /// </summary>
    internal sealed class PefRawFile
    {
        /// <summary>
        /// Creates the file. Lists are copied and read-only.
        /// </summary>
        internal PefRawFile(
            string fileName,
            PefFileRole role,
            bool isFatal,
            bool lossy,
            IEnumerable<PefDiagnostic> diagnostics,
            IEnumerable<string> parts,
            string processInclude,
            PefRawEntity process,
            IEnumerable<PefRawEntity> chapters,
            IEnumerable<PefRawEntity> steps,
            IEnumerable<PefRawEntity> transitions,
            IEnumerable<PefRawEntity> behaviors,
            IEnumerable<PefRawEntity> conditions,
            IEnumerable<PefRawTableEntry> table,
            IEnumerable<PefRawEntity> entities)
        {
            FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
            Role = role;
            Location = role == PefFileRole.Root ? PefFileLocation.Root : PefFileLocation.Part(fileName);
            IsFatal = isFatal;
            Lossy = lossy;
            Diagnostics = new ReadOnlyCollection<PefDiagnostic>(ToList(diagnostics));
            Parts = new ReadOnlyCollection<string>(ToList(parts));
            ProcessInclude = processInclude;
            Process = process;
            Chapters = new ReadOnlyCollection<PefRawEntity>(ToList(chapters));
            Steps = new ReadOnlyCollection<PefRawEntity>(ToList(steps));
            Transitions = new ReadOnlyCollection<PefRawEntity>(ToList(transitions));
            Behaviors = new ReadOnlyCollection<PefRawEntity>(ToList(behaviors));
            Conditions = new ReadOnlyCollection<PefRawEntity>(ToList(conditions));
            Table = new ReadOnlyCollection<PefRawTableEntry>(ToList(table));
            Entities = new ReadOnlyCollection<PefRawEntity>(ToList(entities));
        }

        /// <summary>
        /// The plain file name as given to the reader.
        /// </summary>
        public string FileName { get; }

        /// <summary>
        /// The role the file was read in.
        /// </summary>
        public PefFileRole Role { get; }

        /// <summary>
        /// The file's location: the root, or the part by its file name.
        /// </summary>
        public PefFileLocation Location { get; }

        /// <summary>
        /// True when the file failed before its content could be read: a syntax error, or a header that is not a mechanics header of
        /// version 2. A fatal file holds no content.
        /// </summary>
        public bool IsFatal { get; }

        /// <summary>
        /// True when the reader dropped or ignored something from the file (spec section 14.3). A missing <c>name</c> that is read as
        /// empty does not make a file lossy. A fatal file is never lossy: nothing was loaded from it.
        /// </summary>
        public bool Lossy { get; }

        /// <summary>
        /// The diagnostics of this file, in position order (line, then column). Errors and warnings.
        /// </summary>
        public IReadOnlyList<PefDiagnostic> Diagnostics { get; }

        /// <summary>
        /// True when any diagnostic is one of the 25 errors.
        /// </summary>
        public bool HasErrors => Diagnostics.Any(diagnostic => diagnostic.IsError);

        /// <summary>
        /// The raw names of the root's <c>parts</c> list, in order. Names are not checked here (spec section 9.2). Always empty in a
        /// part.
        /// </summary>
        public IReadOnlyList<string> Parts { get; }

        /// <summary>
        /// The key of the process include of the root (<c>process: "@key"</c>), without the <c>@</c>, or null.
        /// </summary>
        public string ProcessInclude { get; }

        /// <summary>
        /// The process block of this file, or null when the file has none or it was dropped. In a root, a process block is in place
        /// (not a definition); in a part, it is a definition.
        /// </summary>
        public PefRawEntity Process { get; }

        /// <summary>
        /// The top-level chapter definitions that survived, in file order.
        /// </summary>
        public IReadOnlyList<PefRawEntity> Chapters { get; }

        /// <summary>
        /// The top-level step definitions that survived, in file order.
        /// </summary>
        public IReadOnlyList<PefRawEntity> Steps { get; }

        /// <summary>
        /// The top-level transition definitions that survived, in file order.
        /// </summary>
        public IReadOnlyList<PefRawEntity> Transitions { get; }

        /// <summary>
        /// The top-level behaviour definitions that survived, in file order.
        /// </summary>
        public IReadOnlyList<PefRawEntity> Behaviors { get; }

        /// <summary>
        /// The top-level condition definitions that survived, in file order.
        /// </summary>
        public IReadOnlyList<PefRawEntity> Conditions { get; }

        /// <summary>
        /// The <c>ids</c> entries that survived the file's checks and name a slug of the file's tree, in file order.
        /// </summary>
        public IReadOnlyList<PefRawTableEntry> Table { get; }

        /// <summary>
        /// Every surviving entity of this file (the process, the definitions and all in-place entities), in reading order.
        /// </summary>
        public IReadOnlyList<PefRawEntity> Entities { get; }

        private static List<T> ToList<T>(IEnumerable<T> source) where T : class
        {
            var list = new List<T>();
            foreach (var item in source ?? Enumerable.Empty<T>())
            {
                if (item == null)
                {
                    throw new ArgumentException("A null entry is in the file.");
                }

                list.Add(item);
            }

            return list;
        }
    }
}
