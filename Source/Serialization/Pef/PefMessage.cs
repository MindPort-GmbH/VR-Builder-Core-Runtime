using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A report of VR Builder itself, such as a backup that was written or a layout that was laid out afresh (spec section 14.3 and
    /// requirement R17). It is not a spec diagnostic and is not part of <see cref="PefDiagnosticKind"/>.
    /// </summary>
    internal sealed class PefMessage
    {
        /// <summary>
        /// Creates the message.
        /// </summary>
        /// <param name="code">A short stable name for the report, such as <c>Backup</c>.</param>
        /// <param name="text">The report text.</param>
        /// <param name="fileName">The file the report is about, or null.</param>
        /// <param name="path">The location in the file, or null.</param>
        public PefMessage(string code, string text, string fileName = null, string path = null)
        {
            Code = code ?? throw new ArgumentNullException(nameof(code));
            Text = text ?? throw new ArgumentNullException(nameof(text));
            FileName = fileName;
            Path = path;
        }

        /// <summary>
        /// A short stable name for the report.
        /// </summary>
        public string Code { get; }

        /// <summary>
        /// The report text.
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// The file the report is about, or null.
        /// </summary>
        public string FileName { get; }

        /// <summary>
        /// The location in the file, or null.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Text such as <c>Backup: Saved a backup. (Gym.mech.yaml)</c>.
        /// </summary>
        public override string ToString()
        {
            var text = Code + ": " + Text;
            if (FileName != null)
            {
                text += " (" + FileName + (Path != null ? " at " + Path : string.Empty) + ")";
            }

            return text;
        }
    }
}
