using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One syntax error found in pef text, with the 1-based position where it was found.
    /// </summary>
    internal sealed class PefSyntaxError
    {
        /// <summary>
        /// Creates the error.
        /// </summary>
        /// <param name="message">What is wrong.</param>
        /// <param name="line">The 1-based line.</param>
        /// <param name="column">The 1-based column.</param>
        public PefSyntaxError(string message, int line, int column)
        {
            Message = message;
            Line = line;
            Column = column;
        }

        /// <summary>
        /// What is wrong.
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// The 1-based line of the error.
        /// </summary>
        public int Line { get; }

        /// <summary>
        /// The 1-based column of the error.
        /// </summary>
        public int Column { get; }

        /// <summary>
        /// The message with its position, as shown to the user.
        /// </summary>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "line {0}, column {1}: {2}", Line, Column, Message);
        }
    }
}
