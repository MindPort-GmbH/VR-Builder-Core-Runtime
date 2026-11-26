using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A point on a user's canvas: x and y as doubles.
    /// </summary>
    internal readonly struct PefUserPoint : IEquatable<PefUserPoint>
    {
        /// <summary>
        /// Creates the point.
        /// </summary>
        public PefUserPoint(double x, double y)
        {
            X = x;
            Y = y;
        }

        /// <summary>
        /// The horizontal coordinate.
        /// </summary>
        public double X { get; }

        /// <summary>
        /// The vertical coordinate.
        /// </summary>
        public double Y { get; }

        /// <summary>
        /// True for the same coordinates.
        /// </summary>
        public bool Equals(PefUserPoint other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y);
        }

        /// <summary>
        /// True for another point with the same coordinates.
        /// </summary>
        public override bool Equals(object obj)
        {
            return obj is PefUserPoint other && Equals(other);
        }

        /// <summary>
        /// A hash of the coordinates.
        /// </summary>
        public override int GetHashCode()
        {
            return HashCode(X) ^ HashCode(Y);
        }

        private static int HashCode(double value)
        {
            return value.GetHashCode();
        }
    }

    /// <summary>
    /// The view of one chapter in a user file: where its entry node is, the pan and the zoom. Each field is optional.
    /// </summary>
    internal sealed class PefUserChapterView
    {
        /// <summary>
        /// The place of the chapter's entry node, or null when not stored.
        /// </summary>
        public PefUserPoint? EntryPos { get; set; }

        /// <summary>
        /// The pan of the view, or null when not stored.
        /// </summary>
        public PefUserPoint? Pan { get; set; }

        /// <summary>
        /// The zoom of the view, or null when not stored.
        /// </summary>
        public double? Zoom { get; set; }
    }

    /// <summary>
    /// One user's editor state: the exact positions of the steps the user has placed, and the chapter views, by GUID.
    /// </summary>
    internal sealed class PefUserState
    {
        /// <summary>
        /// The exact canvas position of each placed step.
        /// </summary>
        public Dictionary<Guid, PefUserPoint> Steps { get; } = new Dictionary<Guid, PefUserPoint>();

        /// <summary>
        /// The view of each chapter that has one.
        /// </summary>
        public Dictionary<Guid, PefUserChapterView> Chapters { get; } = new Dictionary<Guid, PefUserChapterView>();
    }

    /// <summary>
    /// The result of reading a user file. The user file is not in the spec's section 15 (W35a): its problems are VR Builder
    /// messages, never diagnostics, and they never stop a load. An absent or broken file gives an empty state and its message.
    /// </summary>
    internal sealed class PefUserReadResult
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        internal PefUserReadResult(bool present, PefUserState state, IReadOnlyList<PefMessage> messages)
        {
            Present = present;
            State = state ?? throw new ArgumentNullException(nameof(state));
            Messages = messages ?? throw new ArgumentNullException(nameof(messages));
        }

        /// <summary>
        /// True when the file was read: its header is right.
        /// </summary>
        public bool Present { get; }

        /// <summary>
        /// The state read. Empty when the file is absent or broken.
        /// </summary>
        public PefUserState State { get; }

        /// <summary>
        /// The problems of the file as VR Builder messages (code = the section 15 name of the problem), in reading order.
        /// </summary>
        public IReadOnlyList<PefMessage> Messages { get; }
    }

    /// <summary>
    /// Reads and writes the user file <c>Name.user.yaml</c> (spec section 12.2). The format says only the header, the top level and
    /// that an entity is named by its key; the keys of this file are the plan's. Unknown keys are ignored without a diagnostic, and an
    /// entry that names no entity is ignored without one too.
    /// </summary>
    internal static class PefUserFile
    {
        /// <summary>
        /// The format marker of a user file.
        /// </summary>
        internal const string Format = "pef-user";

        /// <summary>
        /// The version of the user file.
        /// </summary>
        internal const int Version = 2;

        /// <summary>
        /// Reads a user file against the loaded mechanics. Entries are matched to steps and chapters of the process; an entry that
        /// names none is ignored. Each entry is named by <c>id</c>, the GUID, or by <c>slug</c>.
        /// </summary>
        /// <param name="bytes">The file's bytes, or null when there is no user file.</param>
        /// <param name="fileName">The plain file name, for the diagnostics.</param>
        /// <param name="mechanics">The loaded process.</param>
        public static PefUserReadResult Read(byte[] bytes, string fileName, PefReadResult mechanics)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (mechanics == null)
            {
                throw new ArgumentNullException(nameof(mechanics));
            }

            if (bytes == null)
            {
                return new PefUserReadResult(false, new PefUserState(), new List<PefMessage>());
            }

            var diagnostics = new List<PefDiagnostic>();
            PefNode root;
            try
            {
                root = PefYamlReader.Read(bytes);
            }
            catch (PefSyntaxException error)
            {
                foreach (var syntax in error.Errors)
                {
                    diagnostics.Add(new PefDiagnostic(
                        PefDiagnosticKind.Syntax,
                        fileName,
                        null,
                        fileName + ": " + syntax.Message,
                        syntax.Line,
                        syntax.Column));
                }

                return new PefUserReadResult(false, new PefUserState(), ToMessages(diagnostics));
            }

            return ReadTree(root, fileName, mechanics);
        }

        /// <summary>
        /// Reads a user file that is already parsed. The same rules as <see cref="Read"/>; a number that is not finite is dropped
        /// with a message (W35d), so a later save never meets NotFinite.
        /// </summary>
        internal static PefUserReadResult ReadTree(PefNode root, string fileName, PefReadResult mechanics)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (mechanics == null)
            {
                throw new ArgumentNullException(nameof(mechanics));
            }

            var diagnostics = new List<PefDiagnostic>();
            if (!PefFormatHeader.Check(root, fileName, Format, Version, diagnostics))
            {
                return new PefUserReadResult(false, new PefUserState(), ToMessages(diagnostics));
            }

            var reader = new Reader(fileName, mechanics, diagnostics);
            return reader.Run(root);
        }

        /// <summary>
        /// The result for a user file that exists but cannot be read.
        /// </summary>
        public static PefUserReadResult Unreadable(string fileName, string reason)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            var messages = new List<PefMessage>
            {
                new PefMessage(
                    PefDiagnosticKind.PartUnreadable.ToString(),
                    fileName + " cannot be read: " + (reason ?? "unknown reason") + ".",
                    fileName)
            };
            return new PefUserReadResult(false, new PefUserState(), messages);
        }

        /// <summary>
        /// Converts the reader's problems to VR Builder messages, keeping the section 15 name as the code.
        /// </summary>
        private static IReadOnlyList<PefMessage> ToMessages(IEnumerable<PefDiagnostic> diagnostics)
        {
            return diagnostics
                .Select(diagnostic => new PefMessage(diagnostic.Kind.ToString(), diagnostic.Message, diagnostic.FileName, diagnostic.Path))
                .ToList();
        }

        /// <summary>
        /// Writes a user state in canonical form: steps sorted by the lower-case GUID, then chapters, each with its keys in a fixed
        /// order, and only the fields that are set. Refuses a number that is not finite.
        /// </summary>
        /// <exception cref="PefWriteException">A coordinate or zoom is NaN or infinite (NotFinite).</exception>
        public static byte[] Write(PefUserState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var steps = PefNode.Sequence();
            foreach (var pair in state.Steps.OrderBy(pair => pair.Key.ToString("D"), StringComparer.Ordinal))
            {
                var item = PefNode.Mapping();
                item.Add("id", PefNode.Text(pair.Key.ToString("D")));
                item.Add("pos", PointNode(pair.Value));
                steps.Add(item);
            }

            var chapters = PefNode.Sequence();
            foreach (var pair in state.Chapters.OrderBy(pair => pair.Key.ToString("D"), StringComparer.Ordinal))
            {
                var item = PefNode.Mapping();
                item.Add("id", PefNode.Text(pair.Key.ToString("D")));
                if (pair.Value.EntryPos.HasValue)
                {
                    item.Add("entryPos", PointNode(pair.Value.EntryPos.Value));
                }

                if (pair.Value.Pan.HasValue)
                {
                    item.Add("pan", PointNode(pair.Value.Pan.Value));
                }

                if (pair.Value.Zoom.HasValue)
                {
                    item.Add("zoom", PefNode.Float(pair.Value.Zoom.Value));
                }

                chapters.Add(item);
            }

            var root = PefNode.Mapping();
            root.Add("format", PefNode.Text(Format));
            root.Add("version", PefNode.Integer(Version));
            root.Add("steps", steps);
            root.Add("chapters", chapters);
            return PefYamlWriter.WriteBytes(root);
        }

        private static PefNode PointNode(PefUserPoint point)
        {
            var node = PefNode.Mapping();
            node.Add("x", PefNode.Float(point.X));
            node.Add("y", PefNode.Float(point.Y));
            return node;
        }

        /// <summary>
        /// Reads the entries of one user file. A malformed field is reported and dropped; the entry is dropped when its key or its
        /// place is unusable. A second entry for an entity is reported and dropped.
        /// </summary>
        private sealed class Reader
        {
            private readonly string fileName;
            private readonly List<PefDiagnostic> diagnostics;
            private readonly PefDocumentIndex index;
            private readonly Dictionary<string, Guid> slugs = new Dictionary<string, Guid>(StringComparer.Ordinal);
            private readonly PefUserState state = new PefUserState();
            private readonly HashSet<Guid> seenSteps = new HashSet<Guid>();
            private readonly HashSet<Guid> seenChapters = new HashSet<Guid>();

            public Reader(string fileName, PefReadResult mechanics, List<PefDiagnostic> diagnostics)
            {
                this.fileName = fileName;
                this.diagnostics = diagnostics;
                index = mechanics.Document == null ? null : mechanics.Document.BuildIndex();
                if (mechanics.FormRecord != null)
                {
                    foreach (var pair in mechanics.FormRecord.Entries)
                    {
                        if (pair.Value.Slug != null)
                        {
                            slugs[pair.Value.Slug] = pair.Key;
                        }
                    }
                }
            }

            public PefUserReadResult Run(PefNode root)
            {
                for (var i = 0; i < root.Count; i++)
                {
                    var value = root.ValueAt(i);
                    switch (root.Keys[i])
                    {
                        case "steps":
                            ReadList(value, "steps", ReadStep);
                            break;
                        case "chapters":
                            ReadList(value, "chapters", ReadChapter);
                            break;
                        default:
                            // Unknown keys are ignored without a diagnostic (spec 12.2).
                            break;
                    }
                }

                return new PefUserReadResult(true, state, ToMessages(diagnostics));
            }

            private void ReadList(PefNode value, string name, Action<PefNode, string> readEntry)
            {
                if (value.Kind != PefNodeKind.Sequence)
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, name, name + " is not a list; it is read as empty.", value);
                    return;
                }

                for (var i = 0; i < value.Count; i++)
                {
                    readEntry(value.Items[i], PefPath.Index(name, i));
                }
            }

            private void ReadStep(PefNode entry, string path)
            {
                if (!IsMapping(entry, path))
                {
                    return;
                }

                var outcome = ReadKey(entry, path, out var guid, isStep: true);
                if (outcome == PefEntryKeys.Outcome.Dropped || outcome == PefEntryKeys.Outcome.Stale)
                {
                    return;
                }

                if (!entry.TryGet("pos", out var pos))
                {
                    return;
                }

                if (!ReadPoint(pos, PefPath.Key(path, "pos"), out var point))
                {
                    return;
                }

                if (!seenSteps.Add(guid))
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.DuplicateLayoutEntry, fileName, path, "The step already has a position; this entry is dropped.", entry);
                    return;
                }

                state.Steps[guid] = point;
            }

            private void ReadChapter(PefNode entry, string path)
            {
                if (!IsMapping(entry, path))
                {
                    return;
                }

                var outcome = ReadKey(entry, path, out var guid, isStep: false);
                if (outcome == PefEntryKeys.Outcome.Dropped || outcome == PefEntryKeys.Outcome.Stale)
                {
                    return;
                }

                var view = new PefUserChapterView();
                if (entry.TryGet("entryPos", out var entryPos) && ReadPoint(entryPos, PefPath.Key(path, "entryPos"), out var point))
                {
                    view.EntryPos = point;
                }

                if (entry.TryGet("pan", out var pan) && ReadPoint(pan, PefPath.Key(path, "pan"), out var panPoint))
                {
                    view.Pan = panPoint;
                }

                if (entry.TryGet("zoom", out var zoom) && ReadNumber(zoom, PefPath.Key(path, "zoom"), out var number))
                {
                    view.Zoom = number;
                }

                if (!view.EntryPos.HasValue && !view.Pan.HasValue && !view.Zoom.HasValue)
                {
                    return;
                }

                if (!seenChapters.Add(guid))
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.DuplicateLayoutEntry, fileName, path, "The chapter already has a view; this entry is dropped.", entry);
                    return;
                }

                state.Chapters[guid] = view;
            }

            private bool IsMapping(PefNode entry, string path)
            {
                if (entry.Kind == PefNodeKind.Mapping)
                {
                    return true;
                }

                PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, path, "An entry is not a mapping; it is dropped.", entry);
                return false;
            }

            /// <summary>
            /// Reads the key of an entry. A key that names no entity of the wanted kind is ignored silently, as spec 12.2 says.
            /// </summary>
            private PefEntryKeys.Outcome ReadKey(PefNode entry, string path, out Guid guid, bool isStep)
            {
                return PefEntryKeys.Read(
                    entry,
                    fileName,
                    path,
                    slugs,
                    candidate => Names(candidate, isStep),
                    diagnostics,
                    out guid);
            }

            private bool Names(Guid guid, bool isStep)
            {
                var entity = index == null ? null : index.Find(guid);
                return isStep ? entity is PefStep : entity is PefChapter;
            }

            private bool ReadPoint(PefNode node, string path, out PefUserPoint point)
            {
                point = default;
                if (node.Kind != PefNodeKind.Mapping)
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, path, "A position is not a mapping with x and y.", node);
                    return false;
                }

                var x = 0.0;
                var y = 0.0;
                if (!ReadCoordinate(node, "x", path, out x) | !ReadCoordinate(node, "y", path, out y))
                {
                    return false;
                }

                point = new PefUserPoint(x, y);
                return true;
            }

            private bool ReadCoordinate(PefNode point, string key, string path, out double value)
            {
                value = 0;
                var field = PefPath.Key(path, key);
                if (!point.TryGet(key, out var node))
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.Missing, fileName, field, "The position has no " + key + "; it is dropped.", point);
                    return false;
                }

                return ReadNumber(node, field, out value);
            }

            private bool ReadNumber(PefNode node, string path, out double value)
            {
                value = 0;
                switch (node.Kind)
                {
                    case PefNodeKind.Integer:
                        value = node.AsInteger;
                        return true;
                    case PefNodeKind.Float:
                        if (double.IsNaN(node.AsFloat) || double.IsInfinity(node.AsFloat))
                        {
                            PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.NotFinite, fileName, path, "The value is not finite; it is dropped.", node);
                            return false;
                        }

                        value = node.AsFloat;
                        return true;
                    default:
                        PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, path, "The value is not a number; it is dropped.", node);
                        return false;
                }
            }
        }
    }
}
