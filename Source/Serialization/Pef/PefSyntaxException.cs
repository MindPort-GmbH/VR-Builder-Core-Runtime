using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Raised by the pef reader when the text breaks the YAML subset of spec section 3.4, or is not valid YAML.
    /// The reader reports every breach it can find in one pass (spec section 14.1); <see cref="Errors"/> holds all of them.
    /// </summary>
    internal sealed class PefSyntaxException : Exception
    {
        /// <summary>
        /// Creates the exception from the errors of one pass. There must be at least one error.
        /// </summary>
        /// <param name="errors">The errors, in the order they were found.</param>
        public PefSyntaxException(IReadOnlyList<PefSyntaxError> errors)
            : base(FormatMessage(errors))
        {
            if (errors == null || errors.Count == 0)
            {
                throw new ArgumentException("A syntax exception needs at least one error.", nameof(errors));
            }

            Errors = errors.ToList();
        }

        /// <summary>
        /// Creates the exception for a single error.
        /// </summary>
        public PefSyntaxException(string message, int line, int column)
            : this(new[] { new PefSyntaxError(message, line, column) })
        {
        }

        /// <summary>
        /// All errors of the pass, in the order they were found.
        /// </summary>
        public IReadOnlyList<PefSyntaxError> Errors { get; }

        /// <summary>
        /// The 1-based line of the first error.
        /// </summary>
        public int Line => Errors[0].Line;

        /// <summary>
        /// The 1-based column of the first error.
        /// </summary>
        public int Column => Errors[0].Column;

        private static string FormatMessage(IReadOnlyList<PefSyntaxError> errors)
        {
            if (errors == null || errors.Count == 0)
            {
                return "Syntax error";
            }

            var first = "Syntax: " + errors[0];
            return errors.Count == 1 ? first : first + " (and " + (errors.Count - 1) + " more)";
        }
    }
}
