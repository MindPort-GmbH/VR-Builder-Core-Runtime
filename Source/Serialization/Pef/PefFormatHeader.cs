using System.Collections.Generic;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The header check (spec section 3.2) of the small files of section 12: the layout and the user file. Mechanics files have
    /// their own check in <see cref="PefFileReader"/>; this one reports the same names and leaves the mechanics reader untouched.
    /// </summary>
    internal static class PefFormatHeader
    {
        /// <summary>
        /// Checks <c>format</c> and <c>version</c> of a file's root. Reports <c>WrongFormat</c> and <c>UnsupportedVersion</c> and
        /// returns false when either is wrong. A root that is not a mapping is a <c>WrongFormat</c>.
        /// </summary>
        public static bool Check(PefNode root, string fileName, string expectedFormat, int expectedVersion, List<PefDiagnostic> diagnostics)
        {
            if (root == null || root.Kind != PefNodeKind.Mapping)
            {
                PefFileDiagnostics.Add(
                    diagnostics,
                    PefDiagnosticKind.WrongFormat,
                    fileName,
                    null,
                    fileName + ": the file is not a mapping, so its format is missing; expected '" + expectedFormat + "'.",
                    root);
                return false;
            }

            var valid = true;

            root.TryGet("format", out var format);
            if (format == null || format.Kind != PefNodeKind.Text || format.AsText != expectedFormat)
            {
                valid = false;
                PefFileDiagnostics.Add(
                    diagnostics,
                    PefDiagnosticKind.WrongFormat,
                    fileName,
                    "format",
                    fileName + ": format is " + Describe(format) + ", expected '" + expectedFormat + "'.",
                    format ?? root);
            }

            root.TryGet("version", out var version);
            if (version == null || version.Kind != PefNodeKind.Integer || version.AsInteger != expectedVersion)
            {
                valid = false;
                PefFileDiagnostics.Add(
                    diagnostics,
                    PefDiagnosticKind.UnsupportedVersion,
                    fileName,
                    "version",
                    fileName + ": version is " + Describe(version) + ", expected " + expectedVersion.ToString(CultureInfo.InvariantCulture) + ".",
                    version ?? root);
            }

            return valid;
        }

        private static string Describe(PefNode node)
        {
            if (node == null)
            {
                return "missing";
            }

            switch (node.Kind)
            {
                case PefNodeKind.Text:
                    return "'" + node.AsText + "'";
                case PefNodeKind.Integer:
                    return node.AsInteger.ToString(CultureInfo.InvariantCulture);
                default:
                    return "not a " + (node.Kind == PefNodeKind.Mapping ? "mapping" : node.Kind == PefNodeKind.Sequence ? "list" : "plain value");
            }
        }
    }

    /// <summary>
    /// Adds diagnostics for the small files, with the line and column of the node they concern when it has one.
    /// </summary>
    internal static class PefFileDiagnostics
    {
        /// <summary>
        /// Adds one diagnostic. The node gives the line and column; a node made in code has none.
        /// </summary>
        public static void Add(List<PefDiagnostic> diagnostics, PefDiagnosticKind kind, string fileName, string path, string message, PefNode at = null)
        {
            var line = at != null && at.Line > 0 ? (int?)at.Line : null;
            var column = at != null && at.Line > 0 ? (int?)at.Column : null;
            diagnostics.Add(new PefDiagnostic(kind, fileName, path, message, line, column));
        }
    }
}
