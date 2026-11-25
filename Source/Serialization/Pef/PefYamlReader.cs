using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using VRBuilder.Core.Serialization.Pef.ThirdParty.YamlDotNet.Core;
using VRBuilder.Core.Serialization.Pef.ThirdParty.YamlDotNet.Core.Events;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Reads pef text into a <see cref="PefNode"/> tree. It accepts the YAML subset of spec section 3.4 and refuses every other
    /// construct. One pass reports every breach it can find, with its position (spec section 14.1), up to 1000 errors; after
    /// that a notice ends the list (W5). The pass stops early only when the vendored scanner or parser fails, or when the
    /// nesting is deeper than 128 levels. A breach found by the text checks is not repeated by the parser's failure on the same
    /// cause. Nothing else escapes from the reader.
    /// </summary>
    internal static class PefYamlReader
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>
        /// Most errors one pass lists before it stops (W5). The list then ends with one notice.
        /// </summary>
        internal const int MaxErrors = 1000;

        /// <summary>
        /// Reads a file's bytes. A leading byte order mark is skipped; the rest must be strict UTF-8.
        /// </summary>
        /// <exception cref="PefSyntaxException">The bytes break the subset or are not a single document.</exception>
        public static PefNode Read(byte[] bytes)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            if (bytes.LongLength > PefLimits.MaxFileBytes)
            {
                throw new PefSyntaxException("the file is larger than 64 MiB", 1, 1);
            }

            var offset = HasByteOrderMark(bytes) ? 3 : 0;
            string text;
            try
            {
                text = StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                throw new PefSyntaxException("the file is not valid UTF-8", 1, 1);
            }

            return ReadText(text);
        }

        /// <summary>
        /// Reads decoded text. The text must not start with a byte order mark.
        /// </summary>
        /// <exception cref="PefSyntaxException">The text breaks the subset or is not a single document.</exception>
        internal static PefNode ReadText(string text)
        {
            var log = new ErrorLog();

            try
            {
                CheckCharacters(text, log);
            }
            catch (PassStopped)
            {
                // The error list is full; the notice is in the log.
            }

            var textErrors = log.Count > 0;
            try
            {
                CheckDirectives(text, log);
            }
            catch (PassStopped)
            {
                // The error list is full; the notice is in the log.
            }

            textErrors = textErrors || log.Count > 0;
            PefNode root = null;
            try
            {
                // A NUL character ends the vendored scanner's input, so the events after it would only repeat the cause.
                if (text.IndexOf('\0') < 0)
                {
                    root = new EventSource(text, log, textErrors).ReadDocument();
                }
            }
            catch (PassStopped)
            {
                // The errors of the pass are already in the log.
            }

            if (log.Count > 0)
            {
                throw new PefSyntaxException(log.Sorted());
            }

            return root;
        }

        private static bool HasByteOrderMark(byte[] bytes)
        {
            return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        }

        /// <summary>
        /// Reports every raw character outside the YAML 1.2 c-printable set, with its position. Stops at the error cap.
        /// </summary>
        private static void CheckCharacters(string text, ErrorLog log)
        {
            var line = 1;
            var column = 1;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\n' || (c == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
                {
                    line++;
                    column = 1;
                    continue;
                }

                if (IsCPrintableCharacter(c))
                {
                    column++;
                    continue;
                }

                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    column += 2;
                    continue;
                }

                log.Add(new PefSyntaxError(
                    "the character U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + " is not allowed in YAML 1.2 text",
                    line,
                    column));
                column++;
            }
        }

        private static bool IsCPrintableCharacter(char c)
        {
            return c == '\t'
                || c == '\n'
                || c == '\r'
                || (c >= ' ' && c <= '~')
                || c == '\u0085'
                || (c >= (char)0x00A0 && c <= (char)0xD7FF)
                || (c >= (char)0xE000 && c <= (char)0xFFFD);
        }

        /// <summary>
        /// Checks the directives (spec section 3.4 and W4). Directives are the lines that start with '%' before the first line
        /// with content. %YAML must be exactly 1.2 and given once, %TAG is refused, and unknown directives are ignored. A directive
        /// must be followed by the document start "---", both before the first document and after a document end "...".
        /// </summary>
        private static void CheckDirectives(string text, ErrorLog log)
        {
            // Pass 1: the directive section, the lines before the first line with content. Lines are read in place.
            var directiveCount = 0;
            var yamlDirectiveCount = 0;
            var line = 1;
            var index = 0;
            while (index < text.Length)
            {
                var end = LineEnd(text, index);
                if (text[index] == '%')
                {
                    directiveCount++;
                    var content = text.Substring(index, end - index);
                    if (IsDirectiveNamed(content, "%TAG"))
                    {
                        log.Add(new PefSyntaxError("tag directives (%TAG) are not allowed", line, 1));
                    }
                    else if (IsDirectiveNamed(content, "%YAML"))
                    {
                        yamlDirectiveCount++;
                        CheckYamlDirective(content, line, log);
                    }
                }
                else if (!IsBlankOrComment(text, index, end))
                {
                    break;
                }

                index = NextLine(text, end);
                line++;
            }

            if (yamlDirectiveCount > 1)
            {
                log.Add(new PefSyntaxError("the %YAML directive is given more than once", 1, 1));
            }

            // One cause, one error: a missing document start is reported only when no directive is already wrong.
            if (directiveCount > 0 && !log.HasDirectiveError && !(index < text.Length && IsMarkerAt(text, index, LineEnd(text, index), "---")))
            {
                log.Add(new PefSyntaxError("a directive must be followed by the document start '---'", line, 1));
            }

            // Pass 2: a directive after a document end "..." must be followed by a document start "---" before any content.
            var afterDocumentEnd = false;
            var pendingLine = 0;
            line = 1;
            index = 0;
            while (index < text.Length)
            {
                var end = LineEnd(text, index);
                if (IsMarkerAt(text, index, end, "..."))
                {
                    afterDocumentEnd = true;
                    pendingLine = 0;
                }
                else if (IsMarkerAt(text, index, end, "---"))
                {
                    afterDocumentEnd = false;
                    pendingLine = 0;
                }
                else if (afterDocumentEnd && text[index] == '%')
                {
                    if (pendingLine == 0)
                    {
                        pendingLine = line;
                    }
                }
                else if (pendingLine > 0 && !IsBlankOrComment(text, index, end))
                {
                    log.Add(new PefSyntaxError("a directive must be followed by the document start '---'", pendingLine, 1));
                    pendingLine = 0;
                    afterDocumentEnd = false;
                }

                index = NextLine(text, end);
                line++;
            }

            if (pendingLine > 0)
            {
                log.Add(new PefSyntaxError("a directive must be followed by the document start '---'", pendingLine, 1));
            }
        }

        /// <summary>
        /// The index of the line break that ends the line starting at <paramref name="start"/>, or the text length.
        /// </summary>
        private static int LineEnd(string text, int start)
        {
            var end = start;
            while (end < text.Length && text[end] != '\n' && text[end] != '\r')
            {
                end++;
            }

            return end;
        }

        /// <summary>
        /// The index where the line after the one ending at <paramref name="end"/> starts.
        /// </summary>
        private static int NextLine(string text, int end)
        {
            if (end >= text.Length)
            {
                return text.Length + 1;
            }

            return text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
        }

        private static bool IsBlankOrComment(string text, int start, int end)
        {
            var index = start;
            while (index < end && (text[index] == ' ' || text[index] == '\t'))
            {
                index++;
            }

            return index == end || text[index] == '#';
        }

        /// <summary>
        /// True when the line from <paramref name="start"/> to <paramref name="end"/> is the marker at column 0, followed by white space or the end.
        /// </summary>
        private static bool IsMarkerAt(string text, int start, int end, string marker)
        {
            if (end - start < marker.Length || string.CompareOrdinal(text, start, marker, 0, marker.Length) != 0)
            {
                return false;
            }

            return end - start == marker.Length || text[start + marker.Length] == ' ' || text[start + marker.Length] == '\t';
        }

        private static bool IsDirectiveNamed(string content, string name)
        {
            return content.StartsWith(name, StringComparison.Ordinal)
                && (content.Length == name.Length || content[name.Length] == ' ' || content[name.Length] == '\t');
        }

        /// <summary>
        /// %YAML, then white space, then exactly "1.2", then white space or the end of the line.
        /// </summary>
        private static void CheckYamlDirective(string content, int lineNumber, ErrorLog log)
        {
            var index = "%YAML".Length;
            while (index < content.Length && (content[index] == ' ' || content[index] == '\t'))
            {
                index++;
            }

            var start = index;
            while (index < content.Length && content[index] != ' ' && content[index] != '\t')
            {
                index++;
            }

            var version = content.Substring(start, index - start);
            if (version.Length == 0)
            {
                log.Add(new PefSyntaxError("the %YAML directive has no version", lineNumber, 1));
            }
            else if (version != "1.2")
            {
                log.Add(new PefSyntaxError("the YAML version '" + version + "' is not supported, only 1.2", lineNumber, 1));
            }
        }

        /// <summary>
        /// Thrown inside the reader when the pass cannot go on: the error list is full, the vendored parser failed, or the nesting is
        /// too deep.
        /// </summary>
        private sealed class PassStopped : Exception
        {
        }

        /// <summary>
        /// The errors of one pass. Adding past <see cref="MaxErrors"/> adds one notice and stops the pass.
        /// </summary>
        private sealed class ErrorLog
        {
            private readonly List<PefSyntaxError> errors = new List<PefSyntaxError>();
            private bool capped;

            public int Count => errors.Count;

            /// <summary>
            /// The most recent error.
            /// </summary>
            public PefSyntaxError Last()
            {
                return errors[errors.Count - 1];
            }

            /// <summary>
            /// Withdraws an error that a later breach has made a duplicate of the same cause.
            /// </summary>
            public void Remove(PefSyntaxError error)
            {
                errors.Remove(error);
            }

            /// <summary>
            /// True when a text check (character, directive or document marker) has reported an error.
            /// </summary>
            public bool HasDirectiveError => errors.Any(error => error.Message.StartsWith("a directive", StringComparison.Ordinal)
                || error.Message.StartsWith("tag directives", StringComparison.Ordinal)
                || error.Message.StartsWith("the YAML version", StringComparison.Ordinal)
                || error.Message.StartsWith("the %YAML", StringComparison.Ordinal));

            public void Add(PefSyntaxError error)
            {
                if (capped)
                {
                    throw new PassStopped();
                }

                if (errors.Count < MaxErrors)
                {
                    errors.Add(error);
                    return;
                }

                capped = true;
                errors.Add(new PefSyntaxError(
                    "more than " + MaxErrors + " errors; the rest are left out",
                    error.Line,
                    error.Column));
                throw new PassStopped();
            }

            /// <summary>
            /// The errors ordered by position. The notice, if any, stays last.
            /// </summary>
            public IReadOnlyList<PefSyntaxError> Sorted()
            {
                var notice = capped ? errors[errors.Count - 1] : null;
                var listed = capped ? errors.Take(errors.Count - 1) : errors;
                var ordered = listed.OrderBy(error => error.Line).ThenBy(error => error.Column).ToList();
                if (notice != null)
                {
                    ordered.Add(notice);
                }

                return ordered;
            }
        }

        /// <summary>
        /// Walks the vendored parser's events and builds the tree. Breaches are logged and the walk goes on. The depth is checked
        /// before a collection is entered, so the recursion never goes past <see cref="PefLimits.MaxDepth"/>.
        /// </summary>
        private sealed class EventSource
        {
            private readonly ErrorLog log;
            private readonly bool textErrors;
            private readonly IScanner scanner;
            private readonly Parser parser;
            private PefSyntaxError rootNullError;

            public EventSource(string text, ErrorLog log, bool textErrors)
            {
                this.log = log;
                this.textErrors = textErrors;
                scanner = new Scanner(new StringReader(text));
                parser = new Parser(scanner);
            }

            /// <summary>
            /// Reads the one document of the file. Returns null when the pass stopped or the document holds no value.
            /// </summary>
            public PefNode ReadDocument()
            {
                var streamStart = Next();
                if (!(streamStart is StreamStart))
                {
                    Report("the file does not start with a stream", 1, 1);
                    Stop();
                }

                var documentStart = Next();
                if (documentStart is StreamEnd)
                {
                    Report("the file is empty: it holds no document", 1, 1);
                    Stop();
                }

                if (!(documentStart is DocumentStart))
                {
                    ReportEvent("expected a document", documentStart);
                    Stop();
                }

                var rootEvent = Next();
                if (rootEvent == null || rootEvent is DocumentEnd || rootEvent is StreamEnd)
                {
                    ReportEvent("the document holds no value", documentStart);
                    Stop();
                }

                var root = ReadNode(rootEvent, 0);

                var documentEnd = Next();
                if (!(documentEnd is DocumentEnd))
                {
                    ReportEvent("expected the end of the document", documentEnd);
                    Stop();
                }

                var end = Next();
                if (end is DocumentStart)
                {
                    // An empty first document followed by another one is one cause: the second document is the breach.
                    if (rootNullError != null)
                    {
                        log.Remove(rootNullError);
                    }

                    ReportEvent("the file holds more than one document", end);
                    Stop();
                }

                if (!(end is StreamEnd))
                {
                    ReportEvent("expected the end of the file", end);
                    Stop();
                }

                return root;
            }

            /// <summary>
            /// Builds the node that starts with <paramref name="first"/>. Returns null when the node is refused; its errors are
            /// already logged. <paramref name="depth"/> is the level of the parent collection; 0 at the root.
            /// </summary>
            private PefNode ReadNode(ParsingEvent first, int depth)
            {
                switch (first)
                {
                    case Scalar scalar:
                        return ScalarNode(scalar, depth == 0);

                    case SequenceStart sequenceStart:
                        return ReadSequence(sequenceStart, depth);

                    case MappingStart mappingStart:
                        return ReadMapping(mappingStart, depth);

                    case AnchorAlias alias:
                        ReportEvent("aliases (*name) are not allowed", alias);
                        return null;

                    default:
                        ReportEvent("unexpected " + first.GetType().Name, first);
                        Stop();
                        return null;
                }
            }

            private PefNode ReadSequence(SequenceStart start, int depth)
            {
                CheckNodeProperties(start);
                EnterCollection(start, depth);

                // Layout flags are not read from text: the flow style is a writer decision (spec section 13.2).
                var sequence = PefNode.Sequence();
                SetPosition(sequence, start);
                while (true)
                {
                    var next = Next();
                    if (next is SequenceEnd)
                    {
                        return sequence;
                    }

                    if (next == null)
                    {
                        ReportEvent("the sequence is not closed", start);
                        Stop();
                    }

                    var item = ReadNode(next, depth + 1);
                    if (item != null)
                    {
                        sequence.Add(item);
                    }
                }
            }

            private PefNode ReadMapping(MappingStart start, int depth)
            {
                CheckNodeProperties(start);
                EnterCollection(start, depth);

                var mapping = PefNode.Mapping();
                SetPosition(mapping, start);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                while (true)
                {
                    var keyEvent = Next();
                    if (keyEvent is MappingEnd)
                    {
                        return mapping;
                    }

                    if (keyEvent == null)
                    {
                        ReportEvent("the mapping is not closed", start);
                        Stop();
                    }

                    var keyNode = ReadNode(keyEvent, depth + 1);
                    var valueEvent = Next();
                    if (valueEvent == null)
                    {
                        ReportEvent("the mapping is not closed", start);
                        Stop();
                    }

                    var valueNode = ReadNode(valueEvent, depth + 1);

                    if (keyNode == null)
                    {
                        continue;
                    }

                    if (!(keyEvent is Scalar))
                    {
                        ReportEvent("complex keys are not allowed; a key must be a string", keyEvent);
                        continue;
                    }

                    if (keyNode.Kind != PefNodeKind.Text)
                    {
                        ReportEvent("a mapping key must be a string, not a " + keyNode.Kind, keyEvent);
                        continue;
                    }

                    // The key is recorded even when its value was refused, so a repeat is still reported as a duplicate.
                    if (!seen.Add(keyNode.AsText))
                    {
                        ReportEvent("the key '" + keyNode.AsText + "' occurs twice in one mapping", keyEvent);
                        continue;
                    }

                    if (valueNode != null)
                    {
                        mapping.Add(keyNode.AsText, valueNode);
                    }
                }
            }

            private void EnterCollection(NodeEvent start, int depth)
            {
                if (depth + 1 > PefLimits.MaxDepth)
                {
                    ReportEvent("collections nest deeper than " + PefLimits.MaxDepth + " levels", start);
                    Stop();
                }
            }

            /// <summary>
            /// Reports anchors and tags. Returns true when the node has any, so its content is not read again as a plain value.
            /// </summary>
            private bool CheckNodeProperties(NodeEvent node)
            {
                var anchored = !node.Anchor.IsEmpty;
                if (anchored)
                {
                    ReportEvent("anchors (&name) are not allowed", node);
                }

                var tagged = !node.Tag.IsEmpty;
                if (tagged)
                {
                    ReportEvent("tags (!, !!str, ...) are not allowed", node);
                }

                return anchored || tagged;
            }

            /// <summary>
            /// Resolves a scalar by the rules of spec section 3.4. Quoted and block scalars are always text. Returns null when the
            /// scalar is refused; the error is logged. A scalar whose properties were refused is not resolved again.
            /// </summary>
            private PefNode ScalarNode(Scalar scalar, bool documentRoot)
            {
                if (CheckNodeProperties(scalar))
                {
                    return null;
                }

                var before = log.Count;
                var node = scalar.Style == ScalarStyle.Plain
                    ? ResolvePlain(scalar.Value, scalar)
                    : PefNode.Text(scalar.Value);
                if (documentRoot && node == null && log.Count > before)
                {
                    rootNullError = log.Last();
                }

                if (node != null)
                {
                    SetPosition(node, scalar);
                }

                return node;
            }

            private PefNode ResolvePlain(string value, Scalar scalar)
            {
                if (value.Length == 0 || value == "~" || value == "null" || value == "Null" || value == "NULL")
                {
                    ReportEvent("null is not allowed", scalar);
                    return null;
                }

                if (value == "true")
                {
                    return PefNode.Bool(true);
                }

                if (value == "false")
                {
                    return PefNode.Bool(false);
                }

                if (PefScalarSyntax.IsNonFiniteSpelling(value))
                {
                    ReportEvent("NaN and infinity are not allowed", scalar);
                    return null;
                }

                if (PefScalarSyntax.IsDecimalInteger(value))
                {
                    if (!PefNumberParser.TryParseInteger(value, out var integer))
                    {
                        ReportEvent("the integer '" + value + "' is outside the 64-bit signed range", scalar);
                        return null;
                    }

                    return PefNode.Integer(integer);
                }

                if (PefScalarSyntax.IsPrefixedInteger(value, 16) || PefScalarSyntax.IsPrefixedInteger(value, 8))
                {
                    if (!PefNumberParser.TryParsePrefixedInteger(value, out var prefixed))
                    {
                        ReportEvent("the integer '" + value + "' is outside the 64-bit signed range", scalar);
                        return null;
                    }

                    return PefNode.Integer(prefixed);
                }

                if (PefScalarSyntax.IsFloatSpelling(value))
                {
                    if (!PefNumberParser.TryParseFloat(value, out var real))
                    {
                        ReportEvent("the number '" + value + "' is outside the range of a finite double", scalar);
                        return null;
                    }

                    return PefNode.Float(real);
                }

                return PefNode.Text(value);
            }

            private ParsingEvent Next()
            {
                try
                {
                    return parser.MoveNext() ? parser.Current : null;
                }
                catch (YamlException exception)
                {
                    FailParse(exception.Message, (int)exception.Start.Line, (int)exception.Start.Column);
                    return null;
                }
                catch (Exception exception)
                {
                    // The vendored code throws bare exceptions in places; the scanner's cursor is the best position there is.
                    var position = scanner.CurrentPosition;
                    FailParse("the text could not be parsed (" + exception.GetType().Name + ")", (int)position.Line, (int)position.Column);
                    return null;
                }
            }

            /// <summary>
            /// A parser failure ends the pass. When a text check already named the cause, the failure is not listed again.
            /// </summary>
            private void FailParse(string message, int line, int column)
            {
                if (!textErrors)
                {
                    Report(message, line, column);
                }

                Stop();
            }

            private void Report(string message, int line, int column)
            {
                log.Add(new PefSyntaxError(message, line < 1 ? 1 : line, column < 1 ? 1 : column));
            }

            private void ReportEvent(string message, ParsingEvent parsingEvent)
            {
                if (parsingEvent == null)
                {
                    Report(message, 1, 1);
                    return;
                }

                Report(message, (int)parsingEvent.Start.Line, (int)parsingEvent.Start.Column);
            }

            private static void Stop()
            {
                throw new PassStopped();
            }

            private static void SetPosition(PefNode node, ParsingEvent parsingEvent)
            {
                node.Line = (int)parsingEvent.Start.Line;
                node.Column = (int)parsingEvent.Start.Column;
            }
        }
    }
}
