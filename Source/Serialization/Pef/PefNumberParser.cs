using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Exact conversion of pef number spellings. Floats are rounded to the nearest double, ties to even, with integer arithmetic,
    /// so the result does not depend on the runtime's parser. The magnitude of a value is decided from its digit count and
    /// exponent before any big arithmetic, so a huge exponent or a megabyte of digits is refused or taken as zero at once.
    /// Only the first 800 significant digits are kept, plus a sticky digit when anything else is non-zero; that is exact for
    /// rounding a double, whose exact ties have at most 767 significant digits.
    /// </summary>
    internal static class PefNumberParser
    {
        private const int MaxSignificantDigits = 800;

        // A value of decimal magnitude m (value is about 10^(m-1) to 10^m): above 310 it is beyond the largest double,
        // below -330 it is below half the smallest subnormal and rounds to zero.
        private const int OverflowMagnitude = 310;
        private const int UnderflowMagnitude = -330;

        private const int MaxDecimalIntegerDigits = 19;
        private const int MaxPrefixedIntegerDigitsHex = 16;
        private const int MaxPrefixedIntegerDigitsOctal = 22;

        /// <summary>
        /// Parses a decimal integer <c>[-+]?[0-9]+</c> into a 64-bit signed integer. False when it is out of range.
        /// </summary>
        public static bool TryParseInteger(string text, out long value)
        {
            value = 0;
            var index = PefScalarSyntax.SkipSign(text, 0);
            var negative = index > 0 && text[0] == '-';
            index = SkipLeadingZeros(text, index);
            if (text.Length - index > MaxDecimalIntegerDigits)
            {
                return false;
            }

            var magnitude = BigInteger.Parse(text.Substring(index), NumberStyles.None, CultureInfo.InvariantCulture);
            if (negative)
            {
                magnitude = -magnitude;
            }

            if (magnitude < long.MinValue || magnitude > long.MaxValue)
            {
                return false;
            }

            value = (long)magnitude;
            return true;
        }

        /// <summary>
        /// Parses <c>0x</c> or <c>0o</c> digits into a 64-bit signed integer. False when it is out of range.
        /// </summary>
        public static bool TryParsePrefixedInteger(string text, out long value)
        {
            value = 0;
            var radix = text[1] == 'x' ? 16 : 8;
            var index = SkipLeadingZeros(text, 2);
            var maxDigits = radix == 16 ? MaxPrefixedIntegerDigitsHex : MaxPrefixedIntegerDigitsOctal;
            if (text.Length - index > maxDigits)
            {
                return false;
            }

            BigInteger accumulated = 0;
            for (var i = index; i < text.Length; i++)
            {
                accumulated = accumulated * radix + PefScalarSyntax.DigitValue(text[i]);
            }

            if (accumulated > long.MaxValue)
            {
                return false;
            }

            value = (long)accumulated;
            return true;
        }

        /// <summary>
        /// Parses a float spelling <c>[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?</c> to the nearest double.
        /// Returns false when the value is beyond the largest finite double. Underflow is not an error: the value is zero.
        /// </summary>
        public static bool TryParseFloat(string text, out double value)
        {
            value = 0.0;
            var index = 0;
            var negative = false;
            if (index < text.Length && (text[index] == '+' || text[index] == '-'))
            {
                negative = text[index] == '-';
                index++;
            }

            // Every digit of the mantissa, integer and fraction together, and the number of fraction digits.
            var digits = new StringBuilder();
            long fractionDigits = 0;
            var seenPoint = false;
            for (; index < text.Length; index++)
            {
                var c = text[index];
                if (c == '.')
                {
                    seenPoint = true;
                    continue;
                }

                if (c < '0' || c > '9')
                {
                    break;
                }

                digits.Append(c);
                if (seenPoint)
                {
                    fractionDigits++;
                }
            }

            long exponent = 0;
            if (index < text.Length && (text[index] == 'e' || text[index] == 'E'))
            {
                index++;
                var exponentNegative = false;
                if (index < text.Length && (text[index] == '+' || text[index] == '-'))
                {
                    exponentNegative = text[index] == '-';
                    index++;
                }

                var exponentStart = index;
                while (index < text.Length && text[index] >= '0' && text[index] <= '9')
                {
                    index++;
                }

                // An exponent with more than nine digits is far beyond the double range: clamp it, never parse it as a huge number.
                var exponentDigits = text.Substring(exponentStart, index - exponentStart).TrimStart('0');
                exponent = exponentDigits.Length > 9
                    ? 1000000000L
                    : exponentDigits.Length == 0 ? 0L : long.Parse(exponentDigits, CultureInfo.InvariantCulture);
                if (exponentNegative)
                {
                    exponent = -exponent;
                }
            }

            var significant = SkipLeadingZeros(digits.ToString());
            if (significant.Length == 0)
            {
                value = negative ? NegativeZero : 0.0;
                return true;
            }

            // value = significant x 10^(exponent - fractionDigits); the digit count of the stripped string is in "significant".
            var scale = exponent - fractionDigits;
            var magnitude = significant.Length + scale;
            if (magnitude > OverflowMagnitude)
            {
                return false;
            }

            if (magnitude < UnderflowMagnitude)
            {
                value = negative ? NegativeZero : 0.0;
                return true;
            }

            if (significant.Length > MaxSignificantDigits)
            {
                var dropped = significant.Length - MaxSignificantDigits;
                var kept = significant.Substring(0, MaxSignificantDigits);
                var rest = significant.Substring(MaxSignificantDigits);
                scale += dropped;
                if (rest.TrimEnd('0').Length > 0)
                {
                    // Sticky digit: a non-zero rest below the kept digits, one place further down.
                    kept += "1";
                    scale -= 1;
                }

                significant = kept;
            }

            var mantissa = BigInteger.Parse(significant, NumberStyles.None, CultureInfo.InvariantCulture);
            BigInteger numerator;
            BigInteger denominator;
            if (scale >= 0)
            {
                numerator = mantissa * BigInteger.Pow(10, (int)scale);
                denominator = BigInteger.One;
            }
            else
            {
                numerator = mantissa;
                denominator = BigInteger.Pow(10, (int)(-scale));
            }

            if (!TryRoundToDouble(numerator, denominator, out var rounded))
            {
                return false;
            }

            value = negative ? -rounded : rounded;
            return true;
        }

        private static readonly double NegativeZero = BitConverter.Int64BitsToDouble(unchecked((long)0x8000000000000000UL));

        private static int SkipLeadingZeros(string text, int index)
        {
            while (index < text.Length - 1 && text[index] == '0')
            {
                index++;
            }

            return index;
        }

        private static string SkipLeadingZeros(string digits)
        {
            var index = 0;
            while (index < digits.Length && digits[index] == '0')
            {
                index++;
            }

            return digits.Substring(index);
        }

        /// <summary>
        /// Rounds numerator / denominator (both positive) to the nearest double, ties to even. False when the result is infinite.
        /// </summary>
        private static bool TryRoundToDouble(BigInteger numerator, BigInteger denominator, out double result)
        {
            // Pick e so that quotient = floor(numerator / (denominator x 2^e)) has 53 bits, never below the subnormal scale.
            var estimate = (long)Math.Floor(BigInteger.Log(numerator, 2)) - (long)Math.Floor(BigInteger.Log(denominator, 2)) - 53;
            var e = (int)Math.Max(estimate, -1075L);
            BigInteger quotient;
            BigInteger remainder;
            BigInteger divisor;
            while (true)
            {
                BigInteger scaledNumerator = numerator;
                divisor = denominator;
                if (e >= 0)
                {
                    divisor <<= e;
                }
                else
                {
                    scaledNumerator <<= -e;
                }

                quotient = BigInteger.DivRem(scaledNumerator, divisor, out remainder);
                if (quotient >= (BigInteger.One << 53) && e < 2000)
                {
                    e++;
                    continue;
                }

                if (quotient < (BigInteger.One << 52) && e > -1074)
                {
                    e--;
                    continue;
                }

                break;
            }

            if (e < -1074)
            {
                // Subnormal range: the value is measured in units of 2^-1074.
                e = -1074;
                divisor = denominator;
                quotient = BigInteger.DivRem(numerator << 1074, denominator, out remainder);
            }

            var comparison = (remainder * 2).CompareTo(divisor);
            if (comparison > 0 || (comparison == 0 && !quotient.IsEven))
            {
                quotient += 1;
            }

            var mantissa = (long)quotient;
            if (mantissa == (1L << 53))
            {
                mantissa >>= 1;
                e++;
            }

            if (mantissa < (1L << 52))
            {
                // Subnormal (exponent field zero) or zero.
                result = BitConverter.Int64BitsToDouble(mantissa);
                return true;
            }

            var exponentField = e + 52 + 1023;
            if (exponentField >= 0x7FF)
            {
                result = double.PositiveInfinity;
                return false;
            }

            result = BitConverter.Int64BitsToDouble(((long)exponentField << 52) | (mantissa - (1L << 52)));
            return true;
        }
    }
}
