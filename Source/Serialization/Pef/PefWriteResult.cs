using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// What the process writer returns (spec sections 13 and 9, requirement W27f and W27h): the bytes of the root and of every part that
    /// holds entities, and the root's <c>parts</c> list as it is written. The writer does no I/O; the caller stores the files.
    /// </summary>
    internal sealed class PefWriteResult
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        /// <param name="rootFileName">The root's file name, the key of its bytes in <paramref name="files"/>.</param>
        /// <param name="files">The bytes of the root and of each part that is written, by plain file name.</param>
        /// <param name="parts">The entries of the root's <c>parts</c> as written, in order. Unreadable parts are included.</param>
        /// <exception cref="ArgumentNullException">A parameter is null.</exception>
        /// <exception cref="ArgumentException">The root's file name is empty, or <paramref name="files"/> does not hold the root.</exception>
        public PefWriteResult(string rootFileName, IEnumerable<KeyValuePair<string, byte[]>> files, IEnumerable<PefPart> parts)
        {
            RootFileName = rootFileName ?? throw new ArgumentNullException(nameof(rootFileName));
            if (RootFileName.Length == 0)
            {
                throw new ArgumentException("The root file name is empty.", nameof(rootFileName));
            }

            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            var copy = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var pair in files)
            {
                copy.Add(pair.Key, pair.Value);
            }

            if (!copy.ContainsKey(RootFileName))
            {
                throw new ArgumentException("The files do not hold the root.", nameof(files));
            }

            Files = copy;
            Parts = (parts ?? throw new ArgumentNullException(nameof(parts))).ToList();
        }

        /// <summary>
        /// The root's file name.
        /// </summary>
        public string RootFileName { get; }

        /// <summary>
        /// The bytes of the root and of each part that is written, by plain file name. UTF-8 without byte order mark.
        /// </summary>
        public IReadOnlyDictionary<string, byte[]> Files { get; }

        /// <summary>
        /// The entries of the root's <c>parts</c> as written, in order.
        /// </summary>
        public IReadOnlyList<PefPart> Parts { get; }
    }
}
