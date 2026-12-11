// Copyright (c) 2026 MindPort GmbH

using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// One planned file move: the plain file name <see cref="From"/> becomes <see cref="To"/>
    /// in the same process directory. Immutable data holder; no file operation is performed here.
    /// </summary>
    public sealed class PefFileMove : IEquatable<PefFileMove>
    {
        /// <summary>
        /// The current (source) file name, without its directory.
        /// </summary>
        public string From { get; }

        /// <summary>
        /// The new (target) file name, without its directory.
        /// </summary>
        public string To { get; }

        /// <summary>
        /// Creates a move from <paramref name="from"/> to <paramref name="to"/>.
        /// </summary>
        /// <param name="from">The current file name.</param>
        /// <param name="to">The destination file name.</param>
        public PefFileMove(string from, string to)
        {
            From = from;
            To = to;
        }

        /// <summary>
        /// Compares the source and target names using ordinal comparison.
        /// </summary>
        /// <param name="other">The move to compare.</param>
        /// <returns>True when both names match; otherwise false.</returns>
        public bool Equals(PefFileMove other)
        {
            return other != null
                && string.Equals(From, other.From, StringComparison.Ordinal)
                && string.Equals(To, other.To, StringComparison.Ordinal);
        }

        /// <inheritdoc/>
        public override bool Equals(object obj)
        {
            return Equals(obj as PefFileMove);
        }

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = From == null ? 0 : StringComparer.Ordinal.GetHashCode(From);
                return (hash * 397) ^ (To == null ? 0 : StringComparer.Ordinal.GetHashCode(To));
            }
        }

        /// <summary>
        /// Returns the source and target names separated by an arrow.
        /// </summary>
        /// <returns>The move as a readable string.</returns>
        public override string ToString()
        {
            return $"{From} -> {To}";
        }
    }
}
