using System;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A cell of a chapter's grid (spec section 12.1): x counts cells to the right, y counts cells upwards. The cell has no size.
    /// </summary>
    internal readonly struct PefLayoutCell : IEquatable<PefLayoutCell>
    {
        /// <summary>
        /// Creates the cell.
        /// </summary>
        public PefLayoutCell(int x, int y)
        {
            X = x;
            Y = y;
        }

        /// <summary>
        /// The start step's cell, <c>[0, 0]</c>.
        /// </summary>
        public static PefLayoutCell Origin => new PefLayoutCell(0, 0);

        /// <summary>
        /// Cells to the right of the origin, negative to the left.
        /// </summary>
        public int X { get; }

        /// <summary>
        /// Cells upwards from the origin, negative downwards.
        /// </summary>
        public int Y { get; }

        /// <summary>
        /// True for the same x and y.
        /// </summary>
        public bool Equals(PefLayoutCell other)
        {
            return X == other.X && Y == other.Y;
        }

        /// <summary>
        /// True for another cell with the same x and y.
        /// </summary>
        public override bool Equals(object obj)
        {
            return obj is PefLayoutCell other && Equals(other);
        }

        /// <summary>
        /// True for the same x and y.
        /// </summary>
        public static bool operator ==(PefLayoutCell left, PefLayoutCell right)
        {
            return left.Equals(right);
        }

        /// <summary>
        /// True for different x or y.
        /// </summary>
        public static bool operator !=(PefLayoutCell left, PefLayoutCell right)
        {
            return !left.Equals(right);
        }

        /// <summary>
        /// A hash of x and y.
        /// </summary>
        public override int GetHashCode()
        {
            unchecked
            {
                return (X * 397) ^ Y;
            }
        }

        /// <summary>
        /// The cell as <c>[x, y]</c>, the form of the file.
        /// </summary>
        public override string ToString()
        {
            return "[" + X.ToString(CultureInfo.InvariantCulture) + ", " + Y.ToString(CultureInfo.InvariantCulture) + "]";
        }
    }
}
