using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// A step's place on the canvas of an editor, with the key the step writes in the layout (see <see cref="PefLayoutKeys"/>).
    /// Y is the canvas y, which points down, as in Unity.
    /// </summary>
    internal readonly struct PefLayoutPosition
    {
        /// <summary>
        /// Creates the position.
        /// </summary>
        public PefLayoutPosition(Guid step, string key, double x, double y)
        {
            Step = step;
            Key = key;
            X = x;
            Y = y;
        }

        /// <summary>
        /// The step's GUID.
        /// </summary>
        public Guid Step { get; }

        /// <summary>
        /// The step's key as the layout writes it: its slug, or its lower-case GUID.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// Canvas x.
        /// </summary>
        public double X { get; }

        /// <summary>
        /// Canvas y, pointing down.
        /// </summary>
        public double Y { get; }
    }

    /// <summary>
    /// Turns canvas positions into the cells of the layout (spec section 12.1, the editor's part; the spacing and the collision order
    /// are the plan's, see the plan's "Layout and user files" row). The computation is pure.
    /// </summary>
    internal static class PefLayoutCells
    {
        /// <summary>
        /// The largest number of cells a step may lie from the start step (in either direction). A position beyond it has no cell here.
        /// </summary>
        internal const int MaxCellOffset = 1_000_000_000;

        /// <summary>
        /// The cells of the steps of one chapter, counted from its start step. Each offset is divided by <paramref name="spacing"/>
        /// and rounded half away from zero; y is negated, because a larger canvas y is lower. A step whose cell is taken, by the start
        /// step or by an earlier step, moves to the nearest free cell: rings of Manhattan distance around the wanted cell are tried
        /// in order, and within a ring the cells are sorted by x and then y. Steps are placed in key order (<see cref="PefLayoutKeys.Compare"/>),
        /// so the result does not depend on the order of <paramref name="positions"/>.
        /// </summary>
        /// <remarks>
        /// Cost: each wanted cell keeps a cursor (ring and index) into the ring order. Cells only become taken, so a candidate passed
        /// once stays taken and the cursor never moves back. Crowded steps on one cell therefore cost O(n) in total. Steps with many
        /// different wanted cells in one crowded area can still rescan that area once per distinct wanted cell.
        /// </remarks>
        /// <returns>The cell of each step except the start step.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The spacing is not a positive finite number.</exception>
        /// <exception cref="ArgumentException">A position is not finite, a step is given twice, or the start step is not among them.</exception>
        public static IReadOnlyDictionary<Guid, PefLayoutCell> FromPositions(IEnumerable<PefLayoutPosition> positions, Guid startStep, double spacing)
        {
            return FromPositions(positions, startStep, spacing, null);
        }

        /// <summary>
        /// As <see cref="FromPositions(IEnumerable{PefLayoutPosition}, Guid, double)"/>, but some steps already have their cells: each of
        /// <paramref name="fixedCells"/> is taken and is not returned. The steps of <paramref name="fixedCells"/> must not be among
        /// <paramref name="positions"/>. Steps without a fixed cell get the nearest free cell, so they never share one with a fixed step.
        /// </summary>
        /// <exception cref="ArgumentException">As above, and a fixed step is also among the positions.</exception>
        public static IReadOnlyDictionary<Guid, PefLayoutCell> FromPositions(
            IEnumerable<PefLayoutPosition> positions,
            Guid startStep,
            double spacing,
            IEnumerable<KeyValuePair<Guid, PefLayoutCell>> fixedCells)
        {
            if (positions == null)
            {
                throw new ArgumentNullException(nameof(positions));
            }

            if (double.IsNaN(spacing) || double.IsInfinity(spacing) || spacing <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(spacing), "The spacing must be a positive finite number.");
            }

            var all = positions.ToList();
            var seen = new HashSet<Guid>();
            foreach (var position in all)
            {
                if (double.IsNaN(position.X) || double.IsInfinity(position.X) || double.IsNaN(position.Y) || double.IsInfinity(position.Y))
                {
                    throw new ArgumentException("The position of " + position.Step.ToString("D") + " is not finite.", nameof(positions));
                }

                if (position.Key == null)
                {
                    throw new ArgumentException("The position of " + position.Step.ToString("D") + " has no key.", nameof(positions));
                }

                if (!seen.Add(position.Step))
                {
                    throw new ArgumentException("The step " + position.Step.ToString("D") + " is given twice.", nameof(positions));
                }
            }

            if (!seen.Contains(startStep))
            {
                throw new ArgumentException("The start step " + startStep.ToString("D") + " is not among the positions.", nameof(positions));
            }

            var taken = new HashSet<PefLayoutCell> { PefLayoutCell.Origin };
            if (fixedCells != null)
            {
                foreach (KeyValuePair<Guid, PefLayoutCell> fixedCell in fixedCells)
                {
                    if (seen.Contains(fixedCell.Key))
                    {
                        throw new ArgumentException("The step " + fixedCell.Key.ToString("D") + " has a fixed cell and is also among the positions.", nameof(fixedCells));
                    }

                    taken.Add(fixedCell.Value);
                }
            }

            var origin = all.First(position => position.Step == startStep);
            var ordered = all
                .Where(position => position.Step != startStep)
                .OrderBy(position => position.Key, Comparer<string>.Create(PefLayoutKeys.Compare))
                .ToList();

            var cursors = new Dictionary<PefLayoutCell, Cursor>();
            var rings = new RingCache();
            var result = new Dictionary<Guid, PefLayoutCell>();
            foreach (var position in ordered)
            {
                var wanted = new PefLayoutCell(
                    CellOf((position.X - origin.X) / spacing),
                    -CellOf((position.Y - origin.Y) / spacing));

                var cell = taken.Contains(wanted) ? NearestFree(wanted, taken, cursors, rings) : wanted;
                taken.Add(cell);
                result.Add(position.Step, cell);
            }

            return result;
        }

        private static int CellOf(double offset)
        {
            var rounded = Math.Round(offset, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) > MaxCellOffset)
            {
                throw new ArgumentOutOfRangeException("positions", "A position is more than a billion cells from the start step.");
            }

            return (int)rounded;
        }

        /// <summary>
        /// The position in the ring order of one wanted cell: the ring (distance) and the index in that ring. Ring 0 means not started.
        /// </summary>
        private struct Cursor
        {
            public int Ring;
            public int Index;
        }

        /// <summary>
        /// The offsets of each ring, built on demand. Ring d holds the cells at Manhattan distance d from the origin, sorted by x and
        /// then y. Sorting by offset gives the same order as sorting by absolute cell, since every ring is shifted by the same wanted cell.
        /// </summary>
        private sealed class RingCache
        {
            private readonly List<PefLayoutCell[]> rings = new List<PefLayoutCell[]> { new PefLayoutCell[0] };

            public PefLayoutCell[] Get(int distance)
            {
                while (rings.Count <= distance)
                {
                    rings.Add(Build(rings.Count));
                }

                return rings[distance];
            }

            private static PefLayoutCell[] Build(int distance)
            {
                var ring = new List<PefLayoutCell>(4 * distance);
                for (var dx = -distance; dx <= distance; dx++)
                {
                    var rest = distance - Math.Abs(dx);
                    ring.Add(new PefLayoutCell(dx, rest));
                    if (rest != 0)
                    {
                        ring.Add(new PefLayoutCell(dx, -rest));
                    }
                }

                ring.Sort((left, right) => left.X != right.X ? left.X.CompareTo(right.X) : left.Y.CompareTo(right.Y));
                return ring.ToArray();
            }
        }

        /// <summary>
        /// The nearest free cell to <paramref name="wanted"/> in the fixed order: smallest ring first, then by x and y. The cursor of
        /// the wanted cell is advanced past every candidate that is taken; a taken candidate never becomes free again.
        /// </summary>
        private static PefLayoutCell NearestFree(
            PefLayoutCell wanted,
            ISet<PefLayoutCell> taken,
            Dictionary<PefLayoutCell, Cursor> cursors,
            RingCache rings)
        {
            cursors.TryGetValue(wanted, out var cursor);
            if (cursor.Ring == 0)
            {
                cursor.Ring = 1;
            }

            while (true)
            {
                var ring = rings.Get(cursor.Ring);
                while (cursor.Index < ring.Length)
                {
                    var candidate = new PefLayoutCell(wanted.X + ring[cursor.Index].X, wanted.Y + ring[cursor.Index].Y);
                    if (!taken.Contains(candidate))
                    {
                        cursors[wanted] = cursor;
                        return candidate;
                    }

                    cursor.Index++;
                }

                cursor.Ring++;
                cursor.Index = 0;
            }
        }
    }
}
