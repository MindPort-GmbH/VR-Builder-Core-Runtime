using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One diagnostic of spec section 15, with the file it concerns, its location, and, for the errors that name more than one
    /// place (DuplicateId, IncludedTwice, Cycle), the other places as related locations.
    /// </summary>
    internal sealed class PefDiagnostic
    {
        /// <summary>
        /// Creates the diagnostic.
        /// </summary>
        /// <param name="kind">The diagnostic of spec section 15.</param>
        /// <param name="fileName">The plain file name the diagnostic is about.</param>
        /// <param name="path">The location as a path such as <c>process.chapters[1].steps[0].name</c> (see <see cref="PefPath"/>), or null for the file itself.</param>
        /// <param name="message">What is wrong. The wording is free; the kind is the stable name.</param>
        /// <param name="line">The 1-based line in the file, when known.</param>
        /// <param name="column">The 1-based column in the file, when known.</param>
        /// <param name="related">The other places the diagnostic names, in order. Null entries are refused.</param>
        /// <exception cref="ArgumentNullException">The file name or the message is null.</exception>
        /// <exception cref="ArgumentException">A related location is null.</exception>
        public PefDiagnostic(
            PefDiagnosticKind kind,
            string fileName,
            string path,
            string message,
            int? line = null,
            int? column = null,
            IEnumerable<PefLocation> related = null)
        {
            Kind = kind;
            FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
            Path = path;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            Line = line;
            Column = column;

            var copy = new List<PefLocation>();
            foreach (var location in related ?? Enumerable.Empty<PefLocation>())
            {
                if (location == null)
                {
                    throw new ArgumentException("A related location is null.", nameof(related));
                }

                copy.Add(location);
            }

            Related = new ReadOnlyCollection<PefLocation>(copy);
        }

        /// <summary>
        /// The diagnostic of spec section 15.
        /// </summary>
        public PefDiagnosticKind Kind { get; }

        /// <summary>
        /// The plain file name the diagnostic is about.
        /// </summary>
        public string FileName { get; }

        /// <summary>
        /// The location as a path of keys and list positions, or null.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// What is wrong.
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// The 1-based line, when known.
        /// </summary>
        public int? Line { get; }

        /// <summary>
        /// The 1-based column, when known.
        /// </summary>
        public int? Column { get; }

        /// <summary>
        /// The other places the diagnostic names, in order: every other occurrence of a DuplicateId GUID, the other include of an
        /// IncludedTwice definition, or the other definitions on a Cycle. Empty for the other kinds. Read-only.
        /// </summary>
        public IReadOnlyList<PefLocation> Related { get; }

        /// <summary>
        /// True when <see cref="Kind"/> is one of the 25 errors.
        /// </summary>
        public bool IsError => Kind.IsError();

        /// <summary>
        /// Text such as <c>error Dangling in Gym.mech.yaml at process.chapters[1]: message (line 12, column 5)</c>, followed by
        /// <c>(also at ...)</c> with the related locations separated by semicolons when there are any.
        /// </summary>
        public override string ToString()
        {
            var text = (IsError ? "error " : "warning ") + Kind + " in " + FileName;
            if (Path != null)
            {
                text += " at " + Path;
            }

            text += ": " + Message;
            if (Line.HasValue)
            {
                text += " (line " + Line.Value.ToString(CultureInfo.InvariantCulture);
                if (Column.HasValue)
                {
                    text += ", column " + Column.Value.ToString(CultureInfo.InvariantCulture);
                }

                text += ")";
            }

            if (Related.Count > 0)
            {
                text += " (also at " + string.Join("; ", Related.Select(location => location.ToString())) + ")";
            }

            return text;
        }
    }
}
