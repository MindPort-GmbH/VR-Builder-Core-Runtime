using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// What a read produced (spec section 14): the document and its form record, the diagnostics in order, VR Builder's own messages,
    /// and the mechanics files that were loaded lossily (section 14.3).
    ///
    /// File names: <see cref="RootFileName"/>, <see cref="PefDiagnostic.FileName"/>, <see cref="PefPart.FileName"/> in
    /// <see cref="PefFormRecord.Parts"/> and every entry of <see cref="LossyFiles"/> are the same kind of value, a plain file name
    /// as it appears in the root's folder and in <c>parts</c>, compared exactly.
    ///
    /// <see cref="Document"/> and <see cref="FormRecord"/> are null together, when a strict read has an error or the root stopped the
    /// read (the four root-fatal errors of section 14.2); the reader is responsible for that rule. Lists are read-only copies.
    /// </summary>
    internal sealed class PefReadResult
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        /// <param name="mode">The mode the process was read in.</param>
        /// <param name="rootFileName">The plain file name of the root.</param>
        /// <param name="document">The loaded document, or null. Null exactly when <paramref name="formRecord"/> is null.</param>
        /// <param name="formRecord">The form record of the loaded document, or null.</param>
        /// <param name="diagnostics">The diagnostics, in the order they were found. Null entries are refused.</param>
        /// <param name="messages">VR Builder's own messages, in order. Null entries are refused.</param>
        /// <param name="lossyFiles">Plain file names of the mechanics files that lost something on load. Repeats are dropped; the order of first occurrence is kept.</param>
        /// <exception cref="ArgumentNullException">The root file name or a list is null.</exception>
        /// <exception cref="ArgumentException">A list holds null or an empty file name; the document and record are not both given or both null; or a strict read with an error has a document.</exception>
        public PefReadResult(
            PefReadMode mode,
            string rootFileName,
            PefDocument document,
            PefFormRecord formRecord,
            IEnumerable<PefDiagnostic> diagnostics,
            IEnumerable<PefMessage> messages,
            IEnumerable<string> lossyFiles)
        {
            Mode = mode;
            RootFileName = rootFileName ?? throw new ArgumentNullException(nameof(rootFileName));
            if (RootFileName.Length == 0)
            {
                throw new ArgumentException("The root file name is empty.", nameof(rootFileName));
            }

            if ((document == null) != (formRecord == null))
            {
                throw new ArgumentException("The document and its form record are both given or both null.", nameof(formRecord));
            }

            Diagnostics = new ReadOnlyCollection<PefDiagnostic>(
                Copy(diagnostics ?? throw new ArgumentNullException(nameof(diagnostics)), nameof(diagnostics)));
            Messages = new ReadOnlyCollection<PefMessage>(
                Copy(messages ?? throw new ArgumentNullException(nameof(messages)), nameof(messages)));

            var lossy = Copy(lossyFiles ?? throw new ArgumentNullException(nameof(lossyFiles)), nameof(lossyFiles));
            if (lossy.Any(name => name.Length == 0))
            {
                throw new ArgumentException("A lossy file name is empty.", nameof(lossyFiles));
            }

            LossyFiles = new ReadOnlyCollection<string>(lossy.Distinct().ToList());

            HasErrors = Diagnostics.Any(diagnostic => diagnostic.IsError);

            if (mode == PefReadMode.Strict && HasErrors && document != null)
            {
                throw new ArgumentException("A strict read with an error has no document.", nameof(document));
            }

            Document = document;
            FormRecord = formRecord;
        }

        /// <summary>
        /// The mode the process was read in.
        /// </summary>
        public PefReadMode Mode { get; }

        /// <summary>
        /// The plain file name of the root.
        /// </summary>
        public string RootFileName { get; }

        /// <summary>
        /// The loaded document, or null.
        /// </summary>
        public PefDocument Document { get; }

        /// <summary>
        /// The form record of <see cref="Document"/>, or null exactly when the document is null.
        /// </summary>
        public PefFormRecord FormRecord { get; }

        /// <summary>
        /// The diagnostics, in the order they were found. Read-only.
        /// </summary>
        public IReadOnlyList<PefDiagnostic> Diagnostics { get; }

        /// <summary>
        /// VR Builder's own messages, in order. Read-only.
        /// </summary>
        public IReadOnlyList<PefMessage> Messages { get; }

        /// <summary>
        /// Plain file names of the mechanics files that were loaded lossily, each once. Read-only.
        /// </summary>
        public IReadOnlyList<string> LossyFiles { get; }

        /// <summary>
        /// True when any diagnostic is one of the 25 errors. Warnings alone do not count.
        /// </summary>
        public bool HasErrors { get; }

        private static List<T> Copy<T>(IEnumerable<T> source, string name) where T : class
        {
            var copy = new List<T>();
            foreach (var item in source)
            {
                if (item == null)
                {
                    throw new ArgumentException("A null entry is in " + name + ".", name);
                }

                copy.Add(item);
            }

            return copy;
        }
    }
}
