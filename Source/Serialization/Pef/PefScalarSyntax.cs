namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Character-level matchers for the number spellings of the YAML core schema, as spec section 3.4 and Appendix C
    /// use them. Shared by the reader, which resolves plain scalars, and the writer, which decides when a string must be quoted.
    /// </summary>
    internal static class PefScalarSyntax
    {
        /// <summary>
        /// <c>[-+]?[0-9]+</c>.
        /// </summary>
        public static bool IsDecimalInteger(string value)
        {
            var index = SkipSign(value, 0);
            return CountDigits(value, ref index, 10) > 0 && index == value.Length;
        }

        /// <summary>
        /// <c>[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?</c>.
        /// </summary>
        public static bool IsFloatSpelling(string value)
        {
            var index = SkipSign(value, 0);
            if (index < value.Length && value[index] == '.')
            {
                index++;
                if (CountDigits(value, ref index, 10) == 0)
                {
                    return false;
                }
            }
            else
            {
                if (CountDigits(value, ref index, 10) == 0)
                {
                    return false;
                }

                if (index < value.Length && value[index] == '.')
                {
                    index++;
                    CountDigits(value, ref index, 10);
                }
            }

            if (index < value.Length && (value[index] == 'e' || value[index] == 'E'))
            {
                index++;
                index = SkipSign(value, index);
                if (CountDigits(value, ref index, 10) == 0)
                {
                    return false;
                }
            }

            return index == value.Length;
        }

        /// <summary>
        /// <c>0x[0-9a-fA-F]+</c> when <paramref name="radix"/> is 16, <c>0o[0-7]+</c> when it is 8. The prefix is case sensitive.
        /// </summary>
        public static bool IsPrefixedInteger(string value, int radix)
        {
            var prefix = radix == 16 ? "0x" : "0o";
            if (!value.StartsWith(prefix, System.StringComparison.Ordinal))
            {
                return false;
            }

            var index = prefix.Length;
            return CountDigits(value, ref index, radix) > 0 && index == value.Length;
        }

        /// <summary>
        /// <c>[-+]?(\.inf|\.Inf|\.INF)</c> or <c>\.nan|\.NaN|\.NAN</c>.
        /// </summary>
        public static bool IsNonFiniteSpelling(string value)
        {
            if (value == ".nan" || value == ".NaN" || value == ".NAN")
            {
                return true;
            }

            var unsigned = SkipSign(value, 0) == 0 ? value : value.Substring(1);
            return unsigned == ".inf" || unsigned == ".Inf" || unsigned == ".INF";
        }

        /// <summary>
        /// The value of one digit of the given radix (2 to 16), with the letters in either case.
        /// </summary>
        public static int DigitValue(char c)
        {
            if (c >= '0' && c <= '9')
            {
                return c - '0';
            }

            if (c >= 'a' && c <= 'f')
            {
                return c - 'a' + 10;
            }

            return c - 'A' + 10;
        }

        /// <summary>
        /// Whether a character is a digit of the radix (10, 8 or 16).
        /// </summary>
        public static bool IsDigit(char c, int radix)
        {
            if (radix == 10)
            {
                return c >= '0' && c <= '9';
            }

            if (radix == 8)
            {
                return c >= '0' && c <= '7';
            }

            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        /// <summary>
        /// Advances <paramref name="index"/> over the digits of the radix and returns how many there were.
        /// </summary>
        public static int CountDigits(string value, ref int index, int radix)
        {
            var count = 0;
            while (index < value.Length && IsDigit(value[index], radix))
            {
                index++;
                count++;
            }

            return count;
        }

        /// <summary>
        /// Skips one optional sign and returns the index after it.
        /// </summary>
        public static int SkipSign(string value, int index)
        {
            if (index < value.Length && (value[index] == '+' || value[index] == '-'))
            {
                return index + 1;
            }

            return index;
        }
    }
}
