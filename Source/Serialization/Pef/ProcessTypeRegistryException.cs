using System;
using System.Collections.Generic;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Thrown when a <see cref="ProcessTypeRegistry"/> cannot be built. <see cref="Errors"/> holds every problem found, and the message
    /// lists all of them.
    /// </summary>
    public sealed class ProcessTypeRegistryException : Exception
    {
        internal ProcessTypeRegistryException(IReadOnlyList<ProcessTypeRegistryError> errors)
            : base(BuildMessage(errors))
        {
            Errors = errors;
        }

        /// <summary>
        /// Every problem found while building the registry, in the order the types were examined.
        /// </summary>
        public IReadOnlyList<ProcessTypeRegistryError> Errors { get; }

        private static string BuildMessage(IReadOnlyList<ProcessTypeRegistryError> errors)
        {
            var builder = new StringBuilder();
            builder.Append("The process type registry cannot be built. ").Append(errors.Count).Append(" problem(s):");
            foreach (var error in errors)
            {
                builder.AppendLine().Append("  - ").Append(error.Message);
            }

            return builder.ToString();
        }
    }
}
