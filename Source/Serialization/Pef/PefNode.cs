using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The kinds of value a <see cref="PefNode"/> holds.
    /// </summary>
    internal enum PefNodeKind
    {
        /// <summary>An ordered mapping with string keys.</summary>
        Mapping,

        /// <summary>An ordered sequence.</summary>
        Sequence,

        /// <summary>A string.</summary>
        Text,

        /// <summary>A boolean.</summary>
        Boolean,

        /// <summary>A 64-bit signed integer.</summary>
        Integer,

        /// <summary>A finite double.</summary>
        Float
    }

    /// <summary>
    /// The ordered, mutable tree between pef text and the process model. A node is a mapping, a sequence or a scalar
    /// (text, boolean, 64-bit integer or double). Integers and doubles stay distinct: a float 200.0 is not the integer 200.
    /// The node keeps the source line and column of its text for messages. It has no Unity types.
    /// </summary>
    internal sealed class PefNode
    {
        private readonly List<string> keys;
        private readonly Dictionary<string, int> keyIndex;
        private readonly List<PefNode> children;
        private readonly string text;
        private readonly bool boolean;
        private readonly long integer;
        private readonly double real;

        private PefNode(PefNodeKind kind, string text = null, bool boolean = false, long integer = 0, double real = 0.0)
        {
            Kind = kind;
            this.text = text;
            this.boolean = boolean;
            this.integer = integer;
            this.real = real;

            if (kind == PefNodeKind.Mapping)
            {
                keys = new List<string>();
                keyIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            }

            if (kind == PefNodeKind.Mapping || kind == PefNodeKind.Sequence)
            {
                children = new List<PefNode>();
            }
        }

        /// <summary>
        /// The kind of this node.
        /// </summary>
        public PefNodeKind Kind { get; }

        /// <summary>
        /// Layout flag of a sequence: written as a flow sequence such as <c>[1, 0]</c>. Ignored for other kinds.
        /// </summary>
        public bool Flow { get; set; }

        /// <summary>
        /// The 1-based line of this node in its source, or 0 when the node was not read from text.
        /// </summary>
        public int Line { get; set; }

        /// <summary>
        /// The 1-based column of this node in its source, or 0 when the node was not read from text.
        /// </summary>
        public int Column { get; set; }

        /// <summary>
        /// Number of entries of a mapping or items of a sequence. Zero for scalars.
        /// </summary>
        public int Count => children == null ? 0 : children.Count;

        /// <summary>
        /// Creates an empty mapping.
        /// </summary>
        public static PefNode Mapping()
        {
            return new PefNode(PefNodeKind.Mapping);
        }

        /// <summary>
        /// Creates an empty sequence.
        /// </summary>
        /// <param name="flow">Whether the sequence is written in flow style.</param>
        public static PefNode Sequence(bool flow = false)
        {
            return new PefNode(PefNodeKind.Sequence) { Flow = flow };
        }

        /// <summary>
        /// Creates a string node.
        /// </summary>
        /// <param name="value">The text. Must not be null.</param>
        public static PefNode Text(string value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            return new PefNode(PefNodeKind.Text, text: value);
        }

        /// <summary>
        /// Creates a boolean node.
        /// </summary>
        public static PefNode Bool(bool value)
        {
            return new PefNode(PefNodeKind.Boolean, boolean: value);
        }

        /// <summary>
        /// Creates an integer node.
        /// </summary>
        public static PefNode Integer(long value)
        {
            return new PefNode(PefNodeKind.Integer, integer: value);
        }

        /// <summary>
        /// Creates a float node. NaN and infinity are accepted here and refused by the writer.
        /// </summary>
        public static PefNode Float(double value)
        {
            return new PefNode(PefNodeKind.Float, real: value);
        }

        /// <summary>
        /// The text of a string node.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a string.</exception>
        public string AsText
        {
            get
            {
                RequireKind(PefNodeKind.Text);
                return text;
            }
        }

        /// <summary>
        /// The value of a boolean node.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a boolean.</exception>
        public bool AsBool
        {
            get
            {
                RequireKind(PefNodeKind.Boolean);
                return boolean;
            }
        }

        /// <summary>
        /// The value of an integer node.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not an integer.</exception>
        public long AsInteger
        {
            get
            {
                RequireKind(PefNodeKind.Integer);
                return integer;
            }
        }

        /// <summary>
        /// The value of a float node.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a float.</exception>
        public double AsFloat
        {
            get
            {
                RequireKind(PefNodeKind.Float);
                return real;
            }
        }

        /// <summary>
        /// The keys of a mapping, in order.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
        public IReadOnlyList<string> Keys
        {
            get
            {
                RequireKind(PefNodeKind.Mapping);
                return keys;
            }
        }

        /// <summary>
        /// The items of a sequence, in order.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a sequence.</exception>
        public IReadOnlyList<PefNode> Items
        {
            get
            {
                RequireKind(PefNodeKind.Sequence);
                return children;
            }
        }

        /// <summary>
        /// The value at a position of a mapping, in order of the keys.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
        public PefNode ValueAt(int index)
        {
            RequireKind(PefNodeKind.Mapping);
            return children[index];
        }

        /// <summary>
        /// Appends an item to a sequence.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a sequence.</exception>
        public void Add(PefNode item)
        {
            RequireKind(PefNodeKind.Sequence);
            children.Add(RequireNode(item));
        }

        /// <summary>
        /// Adds a key at the end of a mapping.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
        /// <exception cref="ArgumentException">The key is already present.</exception>
        public void Add(string key, PefNode value)
        {
            // Validate everything before the mapping is changed.
            RequireKind(PefNodeKind.Mapping);
            RequireKey(key);
            RequireNode(value);
            if (keyIndex.ContainsKey(key))
            {
                throw new ArgumentException("The mapping already holds the key '" + key + "'.", nameof(key));
            }

            keyIndex.Add(key, keys.Count);
            keys.Add(key);
            children.Add(value);
        }

        /// <summary>
        /// Sets the value of a key. An existing key keeps its position; a new key is appended.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
        public void Set(string key, PefNode value)
        {
            RequireKind(PefNodeKind.Mapping);
            RequireKey(key);
            RequireNode(value);
            if (keyIndex.TryGetValue(key, out var position))
            {
                children[position] = value;
                return;
            }

            Add(key, value);
        }

        /// <summary>
        /// Removes a key and its value from a mapping. Returns false when the key is absent.
        /// </summary>
        /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
        public bool Remove(string key)
        {
            RequireKind(PefNodeKind.Mapping);
            RequireKey(key);
            if (!keyIndex.TryGetValue(key, out var position))
            {
                return false;
            }

            keys.RemoveAt(position);
            children.RemoveAt(position);
            keyIndex.Clear();
            for (var i = 0; i < keys.Count; i++)
            {
                keyIndex.Add(keys[i], i);
            }

            return true;
        }

        /// <summary>
        /// Looks up the value of a key in a mapping.
        /// </summary>
        /// <returns>True when the key is present; the value is then in <paramref name="value"/>.</returns>
        /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
        public bool TryGet(string key, out PefNode value)
        {
            RequireKind(PefNodeKind.Mapping);
            RequireKey(key);
            if (keyIndex.TryGetValue(key, out var position))
            {
                value = children[position];
                return true;
            }

            value = null;
            return false;
        }

        /// <summary>
        /// Deep value equality. Two nodes are equal when they have the same kind and value; mappings compare their keys
        /// and values in order; floats compare by bit pattern, so -0.0 differs from 0.0. Line, column and the flow flag are
        /// layout and do not take part.
        /// </summary>
        public static bool DeepEquals(PefNode left, PefNode right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null || left.Kind != right.Kind)
            {
                return false;
            }

            switch (left.Kind)
            {
                case PefNodeKind.Text:
                    return string.Equals(left.text, right.text, StringComparison.Ordinal);
                case PefNodeKind.Boolean:
                    return left.boolean == right.boolean;
                case PefNodeKind.Integer:
                    return left.integer == right.integer;
                case PefNodeKind.Float:
                    return BitConverter.DoubleToInt64Bits(left.real) == BitConverter.DoubleToInt64Bits(right.real);
                case PefNodeKind.Mapping:
                    if (left.keys.Count != right.keys.Count)
                    {
                        return false;
                    }

                    for (var i = 0; i < left.keys.Count; i++)
                    {
                        if (!string.Equals(left.keys[i], right.keys[i], StringComparison.Ordinal)
                            || !DeepEquals(left.children[i], right.children[i]))
                        {
                            return false;
                        }
                    }

                    return true;
                default:
                    if (left.children.Count != right.children.Count)
                    {
                        return false;
                    }

                    for (var i = 0; i < left.children.Count; i++)
                    {
                        if (!DeepEquals(left.children[i], right.children[i]))
                        {
                            return false;
                        }
                    }

                    return true;
            }
        }

        private void RequireKind(PefNodeKind expected)
        {
            if (Kind != expected)
            {
                throw new InvalidOperationException("The node is a " + Kind + ", not a " + expected + ".");
            }
        }

        private static PefNode RequireNode(PefNode node)
        {
            return node ?? throw new ArgumentNullException(nameof(node));
        }

        private static void RequireKey(string key)
        {
            if (key == null)
            {
                throw new ArgumentNullException(nameof(key));
            }
        }
    }
}
