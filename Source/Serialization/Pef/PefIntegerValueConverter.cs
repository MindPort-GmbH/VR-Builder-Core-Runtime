using System;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts the integer types to and from an integer node. A node holds a 64-bit signed integer (spec 11.3), so an
    /// <c>ulong</c> above <see cref="long.MaxValue"/> cannot be written, and a value outside the declared type cannot be read.
    /// </summary>
    internal sealed class PefIntegerValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType == typeof(int)
                || declaredType == typeof(long)
                || declaredType == typeof(short)
                || declaredType == typeof(ushort)
                || declaredType == typeof(byte)
                || declaredType == typeof(sbyte)
                || declaredType == typeof(uint)
                || declaredType == typeof(ulong);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            if (value is ulong unsigned && unsigned > long.MaxValue)
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "the value " + unsigned.ToString(CultureInfo.InvariantCulture) + " does not fit a 64-bit integer.");
            }

            return PefNode.Integer(Convert.ToInt64(value, CultureInfo.InvariantCulture));
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Integer, path, "an integer");
            var number = node.AsInteger;
            if (!Fits(declaredType, number))
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path,
                    "the integer " + number.ToString(CultureInfo.InvariantCulture) + " is out of the range of " + declaredType.Name + ".");
            }

            return Convert.ChangeType(number, declaredType, CultureInfo.InvariantCulture);
        }

        private static bool Fits(Type type, long number)
        {
            if (type == typeof(int))
            {
                return number >= int.MinValue && number <= int.MaxValue;
            }

            if (type == typeof(short))
            {
                return number >= short.MinValue && number <= short.MaxValue;
            }

            if (type == typeof(sbyte))
            {
                return number >= sbyte.MinValue && number <= sbyte.MaxValue;
            }

            if (type == typeof(byte))
            {
                return number >= byte.MinValue && number <= byte.MaxValue;
            }

            if (type == typeof(ushort))
            {
                return number >= ushort.MinValue && number <= ushort.MaxValue;
            }

            if (type == typeof(uint))
            {
                return number >= uint.MinValue && number <= uint.MaxValue;
            }

            if (type == typeof(ulong))
            {
                return number >= 0;
            }

            return true;
        }
    }
}
