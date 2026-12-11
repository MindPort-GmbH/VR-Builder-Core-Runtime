using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The standard converter set (spec section 11.3) and the helpers the converters share. Specific converters, such as those for the
    /// engine's vectors, come first in the list; the object converter is always last, because it takes any class or interface.
    /// </summary>
    internal static class PefValueConverters
    {
        /// <summary>
        /// The mapping key that holds the registry key of a polymorphic value (spec 11.3). It is reserved: no member may use it.
        /// </summary>
        public const string TypeKey = "Type";

        /// <summary>
        /// The message code of a lossy write.
        /// </summary>
        public const string LossyCode = "Lossy";

        /// <summary>
        /// Builds the dispatch list: the given specific converters, then the standard ones, then the object converter.
        /// </summary>
        /// <param name="specific">Converters for types of the engine. May be null.</param>
        public static IReadOnlyList<IPefValueConverter> Standard(IEnumerable<IPefValueConverter> specific)
        {
            var converters = new List<IPefValueConverter>();
            if (specific != null)
            {
                converters.AddRange(specific);
            }

            converters.Add(new PefBoolValueConverter());
            converters.Add(new PefIntegerValueConverter());
            converters.Add(new PefFloatValueConverter());
            converters.Add(new PefStringValueConverter());
            converters.Add(new PefEnumValueConverter());
            converters.Add(new PefGuidValueConverter());
            converters.Add(new PefListValueConverter());
            converters.Add(new PefDictionaryValueConverter());
            converters.Add(new PefObjectValueConverter());
            return converters.AsReadOnly();
        }

        /// <summary>
        /// Requires a node of the given kind.
        /// </summary>
        /// <exception cref="PefValueException">The node has another kind (WrongKind).</exception>
        public static void Require(PefNode node, PefNodeKind kind, string path, string expected)
        {
            if (node.Kind != kind)
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "expected " + expected + ", found " + DescribeKind(node.Kind) + ".");
            }
        }

        /// <summary>
        /// A float node for a single-precision value, written through its shortest text (spec 11.3, decision W7).
        /// </summary>
        /// <exception cref="PefValueException">The value is NaN or infinite (NotFinite).</exception>
        public static PefNode FloatNode(float value, string path)
        {
            RequireFinite(value, path);
            return PefNode.Float(PefFloatText.ToDouble(value));
        }

        /// <summary>
        /// A float node for a double value.
        /// </summary>
        /// <exception cref="PefValueException">The value is NaN or infinite (NotFinite).</exception>
        public static PefNode FloatNode(double value, string path)
        {
            RequireFinite(value, path);
            return PefNode.Float(value);
        }

        /// <summary>
        /// Reads a finite number, from a float or an integer node (spec 11.3: a type that expects a number accepts an integer).
        /// </summary>
        /// <exception cref="PefValueException">The node is neither, or the number is not finite (WrongKind).</exception>
        public static double ReadDouble(PefNode node, string path)
        {
            double value;
            if (node.Kind == PefNodeKind.Float)
            {
                value = node.AsFloat;
            }
            else if (node.Kind == PefNodeKind.Integer)
            {
                value = node.AsInteger;
            }
            else
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "expected a number, found " + DescribeKind(node.Kind) + ".");
            }

            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "expected a finite number.");
            }

            return value;
        }

        /// <summary>
        /// Reads a finite number that fits a single-precision float.
        /// </summary>
        /// <exception cref="PefValueException">The node is not a finite number, or it is out of the float range (WrongKind).</exception>
        public static float ReadFloat(PefNode node, string path)
        {
            // The shortest text of float.MaxValue reads as a double a little above float.MaxValue and rounds back to it,
            // so the range is checked on the float, not on the double.
            var single = (float)ReadDouble(node, path);
            if (float.IsInfinity(single))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "the number is out of the range of a float.");
            }

            return single;
        }

        /// <summary>
        /// The name of a node kind, for messages.
        /// </summary>
        public static string DescribeKind(PefNodeKind kind)
        {
            switch (kind)
            {
                case PefNodeKind.Mapping:
                    return "a mapping";
                case PefNodeKind.Sequence:
                    return "a list";
                case PefNodeKind.Text:
                    return "text";
                case PefNodeKind.Boolean:
                    return "a boolean";
                case PefNodeKind.Integer:
                    return "an integer";
                default:
                    return "a float";
            }
        }

        private static void RequireFinite(float value, string path)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new PefValueException(PefValueErrorKind.NotFinite, path, "NaN and infinity cannot be written.");
            }
        }

        private static void RequireFinite(double value, string path)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new PefValueException(PefValueErrorKind.NotFinite, path, "NaN and infinity cannot be written.");
            }
        }
    }
}
