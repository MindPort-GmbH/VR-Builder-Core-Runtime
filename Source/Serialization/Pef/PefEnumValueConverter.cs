using System;
using System.Collections.Generic;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts an enum to and from its name (spec 11.3). A flags enum with several bits is written as its names separated by
    /// <c>", "</c>. Reading is case-sensitive, and an unknown name is refused with <see cref="PefValueErrorKind.UnknownName"/>.
    /// Bits are handled as 64-bit unsigned values, so an enum with an underlying <c>ulong</c> works above <see cref="long.MaxValue"/>.
    /// </summary>
    internal sealed class PefEnumValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType.IsEnum;
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var name = Enum.GetName(declaredType, value);
            if (name != null)
            {
                return PefNode.Text(name);
            }

            if (!IsFlags(declaredType))
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "the value of " + declaredType.Name + " has no name.");
            }

            return PefNode.Text(FlagNames(declaredType, value, path));
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Text, path, "the name of a " + declaredType.Name);
            var parts = node.AsText.Split(',');
            if (parts.Length > 1 && !IsFlags(declaredType))
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownName, path, "'" + node.AsText + "' is not one name of " + declaredType.Name + ".");
            }

            var names = Enum.GetNames(declaredType);
            var combined = 0UL;
            foreach (var part in parts)
            {
                var name = part.Trim(' ');
                if (Array.IndexOf(names, name) < 0)
                {
                    throw new PefValueException(
                        PefValueErrorKind.UnknownName, path, "'" + name + "' is not a name of " + declaredType.Name + ".");
                }

                combined |= Bits(Enum.Parse(declaredType, name));
            }

            return Enum.ToObject(declaredType, combined);
        }

        private static bool IsFlags(Type enumType)
        {
            return enumType.IsDefined(typeof(FlagsAttribute), false);
        }

        /// <summary>
        /// The bit pattern of an enum value: the underlying value read as unsigned 64 bits, so a <c>ulong</c> above
        /// <see cref="long.MaxValue"/> and a negative signed value are both represented exactly.
        /// </summary>
        private static ulong Bits(object enumValue)
        {
            return Convert.GetTypeCode(enumValue) == TypeCode.UInt64
                ? Convert.ToUInt64(enumValue, CultureInfo.InvariantCulture)
                : unchecked((ulong)Convert.ToInt64(enumValue, CultureInfo.InvariantCulture));
        }

        private static string FlagNames(Type enumType, object value, string path)
        {
            var raw = Bits(value);
            var chosen = new List<string>();
            var covered = 0UL;
            foreach (var member in Enum.GetNames(enumType))
            {
                var bits = Bits(Enum.Parse(enumType, member));
                if (bits != 0 && (raw & bits) == bits)
                {
                    chosen.Add(member);
                    covered |= bits;
                }
            }

            if (raw == 0 || covered != raw)
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path,
                    "the value " + raw.ToString(CultureInfo.InvariantCulture) + " of " + enumType.Name + " is not made of its names.");
            }

            return string.Join(", ", chosen);
        }
    }
}
