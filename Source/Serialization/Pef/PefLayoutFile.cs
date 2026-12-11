using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The result of reading a layout file (spec sections 12.1, 14.2). A layout file never stops a load: an unreadable or wrong file
    /// is absent (<see cref="Present"/> is false, no entries), and a bad entry is dropped with its diagnostic.
    /// </summary>
    internal sealed class PefLayoutReadResult
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        internal PefLayoutReadResult(bool present, IReadOnlyDictionary<Guid, PefLayoutCell> cells, IReadOnlyList<PefDiagnostic> diagnostics, IReadOnlyDictionary<Guid, PefUserPoint> positions = null)
        {
            Present = present;
            Positions = positions ?? new Dictionary<Guid, PefUserPoint>();
            Cells = cells ?? throw new ArgumentNullException(nameof(cells));
            Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        }

        /// <summary>
        /// True when the file was read: its header is right. A file that is absent or broken is not present.
        /// </summary>
        public bool Present { get; }

        /// <summary>
        /// The legacy relative cells, by step GUID.
        /// </summary>
        public IReadOnlyDictionary<Guid, PefLayoutCell> Cells { get; }

        /// <summary>The shared canvas positions, by step GUID.</summary>
        public IReadOnlyDictionary<Guid, PefUserPoint> Positions { get; }

        /// <summary>
        /// The errors and warnings of the file, in reading order.
        /// </summary>
        public IReadOnlyList<PefDiagnostic> Diagnostics { get; }
    }

    /// <summary>
    /// Reads and writes the layout file <c>Name.layout.yaml</c> (spec section 12.1). Reading is joined to the loaded mechanics by
    /// key only. Writing takes the canvas positions the editor holds and writes them as section 12.1 and 13 describe.
    /// </summary>
    internal static class PefLayoutFile
    {
        /// <summary>
        /// The format marker of a layout file.
        /// </summary>
        internal const string Format = "pef-layout";

        /// <summary>
        /// The version of the layout file.
        /// </summary>
        internal const int Version = 2;

        private static readonly string[] EntryKeys = { "slug", "id", "pos", "relPos" };

        /// <summary>
        /// Reads a layout file against the loaded mechanics.
        /// </summary>
        /// <param name="bytes">The file's bytes, or null when there is no layout file. A missing file is not an error (spec 12.1).</param>
        /// <param name="fileName">The plain file name, for the diagnostics.</param>
        /// <param name="mechanics">The loaded process: its document gives the chapters, its form record the slugs.</param>
        public static PefLayoutReadResult Read(byte[] bytes, string fileName, PefReadResult mechanics)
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
                return Absent();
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

                return new PefLayoutReadResult(false, EmptyCells(), diagnostics);
            }

            if (!PefFormatHeader.Check(root, fileName, Format, Version, diagnostics))
            {
                return new PefLayoutReadResult(false, EmptyCells(), diagnostics);
            }

            return new Reader(fileName, mechanics, diagnostics).Run(root);
        }

        /// <summary>
        /// The result for a layout file that exists but cannot be read, such as a file that is locked. The reason goes in the message.
        /// </summary>
        public static PefLayoutReadResult Unreadable(string fileName, string reason)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            var diagnostics = new List<PefDiagnostic>
            {
                new PefDiagnostic(PefDiagnosticKind.PartUnreadable, fileName, null, fileName + " cannot be read: " + (reason ?? "unknown reason") + ".")
            };
            return new PefLayoutReadResult(false, EmptyCells(), diagnostics);
        }

        /// <summary>Writes canvas positions sorted by their PEF keys as section 13.4 describes.</summary>
        public static byte[] Write(PefDocument document, PefFormRecord form, IReadOnlyDictionary<Guid, PefUserPoint> positions)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            var entries = new List<Entry>();
            foreach (var chapter in PefLayoutScope.Of(document))
            {
                foreach (var step in chapter.Steps)
                {
                    if (positions.TryGetValue(step.Guid, out var position))
                    {
                        var key = PefLayoutKeys.KeyOf(form, step.Guid, out var isSlug);
                        entries.Add(new Entry(key, isSlug, position));
                    }
                }
            }

            entries.Sort((left, right) => PefLayoutKeys.Compare(left.Key, right.Key));

            var list = PefNode.Sequence();
            foreach (var entry in entries)
            {
                var item = PefNode.Mapping();
                item.Add(entry.IsSlug ? "slug" : "id", PefNode.Text(entry.Key));
                var pos = PefNode.Sequence(flow: true);
                pos.Add(PefValueConverters.FloatNode(entry.Position.X, "pos.x"));
                pos.Add(PefValueConverters.FloatNode(entry.Position.Y, "pos.y"));
                item.Add("pos", pos);
                list.Add(item);
            }

            var root = PefNode.Mapping();
            root.Add("format", PefNode.Text(Format));
            root.Add("version", PefNode.Integer(Version));
            root.Add("steps", list);
            return PefYamlWriter.WriteBytes(root);
        }

        private static PefLayoutReadResult Absent()
        {
            return new PefLayoutReadResult(false, EmptyCells(), new List<PefDiagnostic>());
        }

        private static IReadOnlyDictionary<Guid, PefLayoutCell> EmptyCells()
        {
            return new Dictionary<Guid, PefLayoutCell>();
        }

        private readonly struct Entry
        {
            public Entry(string key, bool isSlug, PefUserPoint position)
            {
                Key = key;
                IsSlug = isSlug;
                Position = position;
            }

            public string Key { get; }

            public bool IsSlug { get; }

            public PefUserPoint Position { get; }
        }

        /// <summary>
        /// Reads the entries of one file in file order. Each recovery of section 15 is applied to the entry it concerns; a dropped
        /// entry takes no part in later checks.
        /// </summary>
        private sealed class Reader
        {
            private readonly string fileName;
            private readonly List<PefDiagnostic> diagnostics;
            private readonly Dictionary<Guid, PefLayoutChapter> chapterOfStep = new Dictionary<Guid, PefLayoutChapter>();
            private readonly Dictionary<string, Guid> slugs = new Dictionary<string, Guid>(StringComparer.Ordinal);
            private readonly Dictionary<Guid, Dictionary<PefLayoutCell, Guid>> occupied = new Dictionary<Guid, Dictionary<PefLayoutCell, Guid>>();
            private readonly Dictionary<Guid, PefLayoutCell> accepted = new Dictionary<Guid, PefLayoutCell>();

            private readonly Dictionary<Guid, PefUserPoint> positions = new Dictionary<Guid, PefUserPoint>();

            public Reader(string fileName, PefReadResult mechanics, List<PefDiagnostic> diagnostics)
            {
                this.fileName = fileName;
                this.diagnostics = diagnostics;

                foreach (var chapter in PefLayoutScope.Of(mechanics.Document))
                {
                    foreach (var step in chapter.Steps)
                    {
                        chapterOfStep[step.Guid] = chapter;
                    }
                }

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

            public PefLayoutReadResult Run(PefNode root)
            {
                for (var i = 0; i < root.Count; i++)
                {
                    var key = root.Keys[i];
                    var value = root.ValueAt(i);
                    switch (key)
                    {
                        case "format":
                        case "version":
                            break;
                        case "steps":
                            ReadSteps(value);
                            break;
                        default:
                            PefFileDiagnostics.Add(
                                diagnostics,
                                PefDiagnosticKind.UnknownKey,
                                fileName,
                                PefPath.Key(null, key),
                                "The key '" + key + "' is not a key of a layout file; it is ignored.",
                                value);
                            break;
                    }
                }

                return new PefLayoutReadResult(true, accepted, diagnostics, positions);
            }

            private void ReadSteps(PefNode value)
            {
                if (value.Kind != PefNodeKind.Sequence)
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.WrongType,
                        fileName,
                        "steps",
                        "steps is not a list; it is read as empty.",
                        value);
                    return;
                }

                for (var i = 0; i < value.Count; i++)
                {
                    ReadEntry(value.Items[i], PefPath.Index("steps", i));
                }
            }

            private void ReadEntry(PefNode entry, string path)
            {
                if (entry.Kind != PefNodeKind.Mapping)
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.WrongType,
                        fileName,
                        path,
                        "An entry of steps is not a mapping; it is dropped.",
                        entry);
                    return;
                }

                for (var i = 0; i < entry.Count; i++)
                {
                    var key = entry.Keys[i];
                    if (Array.IndexOf(EntryKeys, key) < 0)
                    {
                        PefFileDiagnostics.Add(
                            diagnostics,
                            PefDiagnosticKind.UnknownKey,
                            fileName,
                            PefPath.Key(path, key),
                            "The key '" + key + "' is not a key of a layout entry; it is ignored.",
                            entry.ValueAt(i));
                    }
                }

                var outcome = PefEntryKeys.Read(
                    entry,
                    fileName,
                    path,
                    slugs,
                    step => chapterOfStep.ContainsKey(step),
                    diagnostics,
                    out var stepGuid);

                if (outcome == PefEntryKeys.Outcome.Dropped)
                {
                    return;
                }

                if (outcome == PefEntryKeys.Outcome.Stale)
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.StaleLayoutEntry,
                        fileName,
                        path,
                        "The entry names no step of a chapter; it is dropped.",
                        entry);
                    return;
                }

                if (accepted.ContainsKey(stepGuid) || positions.ContainsKey(stepGuid))
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.DuplicateLayoutEntry,
                        fileName,
                        path,
                        "The step already has an entry; this one is dropped.",
                        entry);
                    return;
                }

                if (entry.TryGet("pos", out var pos))
                {
                    if (ReadPosition(pos, PefPath.Key(path, "pos"), out var position))
                    {
                        positions.Add(stepGuid, position);
                    }
                    return;
                }

                var chapter = chapterOfStep[stepGuid];
                if (stepGuid == chapter.Start)
                {
                    // The start step has no cell. Its entry is ignored without a warning (R13).
                    return;
                }

                if (!entry.TryGet("relPos", out var relPos))
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.Missing, fileName, path, "The entry has neither pos nor relPos; it is dropped.", entry);
                    return;
                }

                if (!ReadCell(relPos, path, out var cell))
                {
                    return;
                }

                if (cell == PefLayoutCell.Origin)
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.LayoutCollision,
                        fileName,
                        path,
                        "The cell " + cell + " is the start step's; the entry is dropped.",
                        relPos);
                    return;
                }

                if (!occupied.TryGetValue(chapter.Chapter, out var cells))
                {
                    cells = new Dictionary<PefLayoutCell, Guid>();
                    occupied.Add(chapter.Chapter, cells);
                }

                if (cells.ContainsKey(cell))
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.LayoutCollision,
                        fileName,
                        path,
                        "The cell " + cell + " is taken by another step of the chapter; the entry is dropped.",
                        relPos);
                    return;
                }

                cells.Add(cell, stepGuid);
                accepted.Add(stepGuid, cell);
            }

            private bool ReadPosition(PefNode node, string path, out PefUserPoint position)
            {
                position = default;
                if (node.Kind != PefNodeKind.Sequence || node.Count != 2)
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, path,
                        "pos is not a pair [x, y] of numbers; the entry is dropped.", node);
                    return false;
                }

                try
                {
                    double x = PefValueConverters.ReadDouble(node.Items[0], path);
                    double y = PefValueConverters.ReadDouble(node.Items[1], path);
                    position = new PefUserPoint(x, y);
                    return true;
                }
                catch (PefValueException exception)
                {
                    PefFileDiagnostics.Add(diagnostics, PefDiagnosticKind.WrongType, fileName, path, exception.Message, node);
                    return false;
                }
            }

            private bool ReadCell(PefNode relPos, string path, out PefLayoutCell cell)
            {
                cell = default;
                if (relPos.Kind != PefNodeKind.Sequence || relPos.Count != 2)
                {
                    PefFileDiagnostics.Add(
                        diagnostics,
                        PefDiagnosticKind.WrongType,
                        fileName,
                        path,
                        "relPos is not a pair [x, y] of whole numbers; the entry is dropped.",
                        relPos);
                    return false;
                }

                var values = new long[2];
                for (var i = 0; i < 2; i++)
                {
                    var item = relPos.Items[i];
                    if (item.Kind != PefNodeKind.Integer || item.AsInteger < int.MinValue || item.AsInteger > int.MaxValue)
                    {
                        PefFileDiagnostics.Add(
                            diagnostics,
                            PefDiagnosticKind.WrongType,
                            fileName,
                            path,
                            "relPos holds a value that is not a whole number; the entry is dropped.",
                            item);
                        return false;
                    }

                    values[i] = item.AsInteger;
                }

                cell = new PefLayoutCell((int)values[0], (int)values[1]);
                return true;
            }
        }
    }
}
