using System;
using System.Globalization;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Writes a <see cref="PefNode"/> tree as pef text, exactly as spec section 13.2 and Appendix C describe: UTF-8 without
    /// byte order mark, line feeds, one line feed at the end, two spaces of indentation, lists indented under their key,
    /// flow only for sequences flagged as flow. Refusals (W1, W2, W3, NotFinite) are raised before any text is returned.
    /// </summary>
    internal static class PefYamlWriter
    {
        /// <summary>
        /// Writes the tree as text.
        /// </summary>
        /// <exception cref="PefWriteException">A value is refused, or the text would exceed the limits.</exception>
        public static string WriteText(PefNode root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            var emitter = new Emitter();
            emitter.WriteDocument(root);
            var text = emitter.ToString();

            if (Encoding.UTF8.GetByteCount(text) > PefLimits.MaxFileBytes)
            {
                throw new PefWriteException(PefWriteErrorKind.TooLarge, "the output exceeds 64 MiB of UTF-8");
            }

            return text;
        }

        /// <summary>
        /// Writes the tree as UTF-8 bytes without byte order mark.
        /// </summary>
        /// <exception cref="PefWriteException">A value is refused, or the output would exceed the limits.</exception>
        public static byte[] WriteBytes(PefNode root)
        {
            var text = WriteText(root);
            return new UTF8Encoding(false, false).GetBytes(text);
        }

        /// <summary>
        /// Quotes a string if and only if Appendix C requires it, and escapes it in that case. Used for values and keys.
        /// </summary>
        /// <exception cref="PefWriteException">The string holds a lone surrogate, U+FFFE or U+FFFF (InvalidCharacter).</exception>
        internal static string FormatString(string value)
        {
            ValidateCharacters(value);
            return NeedsQuotes(value) ? Quote(value) : value;
        }

        private static void ValidateCharacters(string value)
        {
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                    continue;
                }

                if (char.IsSurrogate(c) || c == (char)0xFFFE || c == (char)0xFFFF)
                {
                    throw new PefWriteException(
                        PefWriteErrorKind.InvalidCharacter,
                        "the character U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + " cannot be written");
                }
            }
        }

        /// <summary>
        /// Appendix C, rules 1 to 6.
        /// </summary>
        private static bool NeedsQuotes(string value)
        {
            // Rule 1: empty.
            if (value.Length == 0)
            {
                return true;
            }

            // Rule 2: first character is white space or an indicator.
            var first = CodePointAt(value, 0);
            if (IsWhiteSpace(first) || IsIndicator(first))
            {
                return true;
            }

            // Rule 3: last character is white space or a colon.
            var last = CodePointBefore(value, value.Length);
            if (IsWhiteSpace(last) || last == ':')
            {
                return true;
            }

            // Rule 4: ": ", " #" or a control character.
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (c == ':' && i + 1 < value.Length && value[i + 1] == ' ')
                {
                    return true;
                }

                if (c == '#' && i > 0 && value[i - 1] == ' ')
                {
                    return true;
                }

                if (char.GetUnicodeCategory(c) == UnicodeCategory.Control)
                {
                    return true;
                }
            }

            // Rule 5: boolean, null and YAML 1.1 words, ignoring ASCII case.
            if (IsAsciiWordIgnoreCase(value, "true") || IsAsciiWordIgnoreCase(value, "false")
                || IsAsciiWordIgnoreCase(value, "yes") || IsAsciiWordIgnoreCase(value, "no")
                || IsAsciiWordIgnoreCase(value, "on") || IsAsciiWordIgnoreCase(value, "off")
                || IsAsciiWordIgnoreCase(value, "y") || IsAsciiWordIgnoreCase(value, "n")
                || IsAsciiWordIgnoreCase(value, "null") || value == "~")
            {
                return true;
            }

            // Rule 6: reads as a number. A GUID shape is exempt and stays plain.
            if (IsGuidShape(value))
            {
                return false;
            }

            return ReadsAsNumber(value);
        }

        private static bool ReadsAsNumber(string value)
        {
            // Decimal and exponent numbers.
            if (PefScalarSyntax.IsDecimalInteger(value) || PefScalarSyntax.IsFloatSpelling(value))
            {
                return true;
            }

            // inf, infinity and nan in any case, with an optional sign.
            var unsigned = PefScalarSyntax.SkipSign(value, 0) == 0 ? value : value.Substring(1);
            var lower = AsciiLowerCase(unsigned);
            if (lower == "inf" || lower == "infinity" || lower == "nan")
            {
                return true;
            }

            // After an optional sign, ignoring case: 0x, 0o or 0b, or .inf and .nan.
            if (lower.StartsWith("0x", StringComparison.Ordinal) || lower.StartsWith("0o", StringComparison.Ordinal)
                || lower.StartsWith("0b", StringComparison.Ordinal) || lower == ".inf" || lower == ".nan")
            {
                return true;
            }

            // Only ASCII digits and _ . : + - e E.
            foreach (var c in value)
            {
                var allowed = (c >= '0' && c <= '9') || c == '_' || c == '.' || c == ':' || c == '+' || c == '-' || c == 'e' || c == 'E';
                if (!allowed)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsIndicator(int codePoint)
        {
            switch (codePoint)
            {
                case '-':
                case '?':
                case ':':
                case ',':
                case '[':
                case ']':
                case '{':
                case '}':
                case '#':
                case '&':
                case '*':
                case '!':
                case '|':
                case '>':
                case '\'':
                case '"':
                case '%':
                case '@':
                case '`':
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The Unicode property White_Space. U+FEFF is not white space.
        /// </summary>
        private static bool IsWhiteSpace(int codePoint)
        {
            return (codePoint >= 0x0009 && codePoint <= 0x000D)
                || codePoint == 0x0020
                || codePoint == 0x0085
                || codePoint == 0x00A0
                || codePoint == 0x1680
                || (codePoint >= 0x2000 && codePoint <= 0x200A)
                || codePoint == 0x2028
                || codePoint == 0x2029
                || codePoint == 0x202F
                || codePoint == 0x205F
                || codePoint == 0x3000;
        }

        private static bool IsAsciiWordIgnoreCase(string value, string word)
        {
            return string.Equals(AsciiLowerCase(value), word, StringComparison.Ordinal);
        }

        /// <summary>
        /// Lower-cases the ASCII letters only, so that non-ASCII text keeps its characters.
        /// </summary>
        private static string AsciiLowerCase(string value)
        {
            var chars = value.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= 'A' && chars[i] <= 'Z')
                {
                    chars[i] = (char)(chars[i] + ('a' - 'A'));
                }
            }

            return new string(chars);
        }

        private static bool IsGuidShape(string value)
        {
            if (value.Length != 36)
            {
                return false;
            }

            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (i == 8 || i == 13 || i == 18 || i == 23)
                {
                    if (c != '-')
                    {
                        return false;
                    }
                }
                else if (!PefScalarSyntax.IsDigit(c, 16))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Wraps the string in double quotes and escapes it. Control characters other than tab, line feed and carriage return
        /// become <c>\u</c> and four lower-case hex digits. Everything else, U+2028, U+2029 and U+FEFF included, is written as it is.
        /// </summary>
        private static string Quote(string value)
        {
            var builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    default:
                        if (char.GetUnicodeCategory(c) == UnicodeCategory.Control)
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }

        private static int CodePointAt(string value, int index)
        {
            if (char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                return char.ConvertToUtf32(value[index], value[index + 1]);
            }

            return value[index];
        }

        private static int CodePointBefore(string value, int end)
        {
            var index = end - 1;
            if (index > 0 && char.IsLowSurrogate(value[index]) && char.IsHighSurrogate(value[index - 1]))
            {
                return char.ConvertToUtf32(value[index - 1], value[index]);
            }

            return value[index];
        }

        /// <summary>
        /// Writes the document with the block layout of Appendix C.
        /// </summary>
        private sealed class Emitter
        {
            private readonly StringBuilder builder = new StringBuilder();

            public override string ToString()
            {
                return builder.ToString();
            }

            public void WriteDocument(PefNode root)
            {
                CheckRoot(root);
                switch (root.Kind)
                {
                    case PefNodeKind.Mapping:
                        if (root.Count == 0)
                        {
                            AppendLine("{}");
                        }
                        else
                        {
                            WriteMapping(root, 0, false, 1);
                        }

                        break;
                    case PefNodeKind.Sequence:
                        if (root.Count == 0)
                        {
                            AppendLine("[]");
                        }
                        else if (IsFlowable(root))
                        {
                            AppendLine(FlowText(root));
                        }
                        else
                        {
                            WriteSequence(root, 0, 1);
                        }

                        break;
                    default:
                        AppendLine(ScalarText(root));
                        break;
                }
            }

            private void WriteMapping(PefNode mapping, int column, bool dashFirst, int depth)
            {
                CheckDepth(depth);
                var first = true;
                for (var i = 0; i < mapping.Count; i++)
                {
                    var lead = first && dashFirst ? Spaces(column - 2) + "- " : Spaces(column);
                    first = false;

                    var key = FormatString(mapping.Keys[i]);
                    if (key.Length > PefLimits.MaxImplicitKeyLength)
                    {
                        throw new PefWriteException(
                            PefWriteErrorKind.KeyTooLong,
                            "the key '" + mapping.Keys[i] + "' is " + key.Length + " units long, the limit is " + PefLimits.MaxImplicitKeyLength);
                    }

                    WriteEntry(lead + key, mapping.ValueAt(i), column, depth);
                }
            }

            /// <summary>
            /// Writes <c>lead key: value</c>, where <paramref name="leadAndKey"/> already holds the indentation and the key.
            /// </summary>
            private void WriteEntry(string leadAndKey, PefNode value, int column, int depth)
            {
                // VRB patch: every collection is a level, empty and inline ones included (W1).
                CheckCollectionDepth(value, depth + 1);
                switch (value.Kind)
                {
                    case PefNodeKind.Mapping:
                        if (value.Count == 0)
                        {
                            AppendLine(leadAndKey + ": {}");
                        }
                        else
                        {
                            AppendLine(leadAndKey + ":");
                            WriteMapping(value, column + 2, false, depth + 1);
                        }

                        break;

                    case PefNodeKind.Sequence:
                        if (value.Count == 0)
                        {
                            AppendLine(leadAndKey + ": []");
                        }
                        else if (IsFlowable(value))
                        {
                            AppendLine(leadAndKey + ": " + FlowText(value));
                        }
                        else
                        {
                            AppendLine(leadAndKey + ":");
                            WriteSequence(value, column + 2, depth + 1);
                        }

                        break;

                    default:
                        AppendLine(leadAndKey + ": " + ScalarText(value));
                        break;
                }
            }

            private void WriteSequence(PefNode sequence, int column, int depth)
            {
                CheckDepth(depth);
                for (var i = 0; i < sequence.Count; i++)
                {
                    var item = sequence.Items[i];
                    CheckCollectionDepth(item, depth + 1); // VRB patch: empty and inline items are levels too (W1)
                    var lead = Spaces(column);
                    switch (item.Kind)
                    {
                        case PefNodeKind.Mapping:
                            if (item.Count == 0)
                            {
                                AppendLine(lead + "- {}");
                            }
                            else
                            {
                                WriteMapping(item, column + 2, true, depth + 1);
                            }

                            break;

                        case PefNodeKind.Sequence:
                            if (item.Count == 0)
                            {
                                AppendLine(lead + "- []");
                            }
                            else if (IsFlowable(item))
                            {
                                AppendLine(lead + "- " + FlowText(item));
                            }
                            else
                            {
                                AppendLine(lead + "-");
                                WriteSequence(item, column + 2, depth + 1);
                            }

                            break;

                        default:
                            AppendLine(lead + "- " + ScalarText(item));
                            break;
                    }
                }
            }

            /// <summary>
            /// A sequence is written in flow style only when it is flagged as flow and every item is an integer: the layout
            /// cells of spec section 13.2. Any other sequence is a block sequence.
            /// </summary>
            private static bool IsFlowable(PefNode sequence)
            {
                if (!sequence.Flow || sequence.Count == 0)
                {
                    return false;
                }

                foreach (var item in sequence.Items)
                {
                    if (item.Kind != PefNodeKind.Integer)
                    {
                        return false;
                    }
                }

                return true;
            }

            /// <summary>
            /// Refuses a collection that would sit deeper than the limit. Empty and inline collections count as levels too.
            /// </summary>
            private static void CheckCollectionDepth(PefNode node, int level)
            {
                if (node.Kind == PefNodeKind.Mapping || node.Kind == PefNodeKind.Sequence)
                {
                    CheckDepth(level);
                }
            }

            /// <summary>
            /// Refuses a process file whose root is not a mapping, or whose root keys cannot start a line at column 0: a key
            /// that renders as a document end marker "..." or starts with U+FEFF (byte order mark). Appendix C is not changed for this.
            /// </summary>
            private static void CheckRoot(PefNode root)
            {
                if (root.Kind != PefNodeKind.Mapping)
                {
                    throw new PefWriteException(PefWriteErrorKind.RootNotMapping, "the root of a pef file must be a mapping");
                }

                foreach (var key in root.Keys)
                {
                    var rendered = FormatString(key);
                    var endsMarker = rendered.StartsWith("...", StringComparison.Ordinal)
                        && (rendered.Length == 3 || rendered[3] == ' ' || rendered[3] == '\t');
                    if (endsMarker || rendered.StartsWith(((char)0xFEFF).ToString(), StringComparison.Ordinal))
                    {
                        throw new PefWriteException(
                            PefWriteErrorKind.RootKeyNotRepresentable,
                            "the root key '" + key + "' cannot start a line at column 0");
                    }
                }
            }

            private static string FlowText(PefNode sequence)
            {
                var parts = new string[sequence.Count];
                for (var i = 0; i < parts.Length; i++)
                {
                    parts[i] = ScalarText(sequence.Items[i]);
                }

                return "[" + string.Join(", ", parts) + "]";
            }

            private static string ScalarText(PefNode node)
            {
                switch (node.Kind)
                {
                    case PefNodeKind.Text:
                        return FormatString(node.AsText);
                    case PefNodeKind.Boolean:
                        return node.AsBool ? "true" : "false";
                    case PefNodeKind.Integer:
                        return node.AsInteger.ToString(CultureInfo.InvariantCulture);
                    case PefNodeKind.Float:
                        return PefFloatFormatter.Format(node.AsFloat);
                    default:
                        throw new InvalidOperationException("A " + node.Kind + " is not a scalar.");
                }
            }

            private static void CheckDepth(int depth)
            {
                if (depth > PefLimits.MaxDepth)
                {
                    throw new PefWriteException(
                        PefWriteErrorKind.TooDeep,
                        "the output nests collections deeper than " + PefLimits.MaxDepth + " levels");
                }
            }

            private static string Spaces(int count)
            {
                return count <= 0 ? string.Empty : new string(' ', count);
            }

            private void AppendLine(string line)
            {
                builder.Append(line).Append('\n');
            }
        }
    }
}
