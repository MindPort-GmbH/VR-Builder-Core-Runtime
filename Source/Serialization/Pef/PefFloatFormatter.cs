using System;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Prints doubles as pef floats (spec Appendix C, decision R15). The text uses the fewest significant digits that read
    /// back as the same bit pattern, always with a decimal point, invariant culture. Fixed notation is used from 1e-4
    /// inclusive to below 1e16; outside that range the mantissa has a point and an exponent, as in <c>1.0e-7</c>.
    /// </summary>
    internal static class PefFloatFormatter
    {
        private const double LowestFixedMagnitude = 1e-4;
        private const double HighestFixedMagnitudeExclusive = 1e16;

        /// <summary>
        /// Formats a finite double.
        /// </summary>
        /// <exception cref="PefWriteException">The value is NaN or infinite (NotFinite).</exception>
        public static string Format(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new PefWriteException(PefWriteErrorKind.NotFinite, "NaN and infinity cannot be written as a pef float");
            }

            var negative = BitConverter.DoubleToInt64Bits(value) < 0;
            if (value == 0.0)
            {
                return negative ? "-0.0" : "0.0";
            }

            ShortestDigits(value, out var digits, out var exponent);
            var magnitude = Math.Abs(value);
            var sign = negative ? "-" : string.Empty;

            if (magnitude < LowestFixedMagnitude || magnitude >= HighestFixedMagnitudeExclusive)
            {
                var fraction = digits.Length > 1 ? digits.Substring(1) : "0";
                return sign + digits[0] + "." + fraction + "e" + exponent.ToString(CultureInfo.InvariantCulture);
            }

            string body;
            if (exponent >= 0)
            {
                var integerLength = exponent + 1;
                var integerPart = digits.Length >= integerLength
                    ? digits.Substring(0, integerLength)
                    : digits + new string('0', integerLength - digits.Length);
                var fractionPart = digits.Length > integerLength ? digits.Substring(integerLength) : "0";
                body = integerPart + "." + fractionPart;
            }
            else
            {
                body = "0." + new string('0', -exponent - 1) + digits;
            }

            return sign + body;
        }

        /// <summary>
        /// The shortest digits that read back as the same double, by exact integer arithmetic (<see cref="PefDoubleDigits"/>).
        /// The result does not depend on the runtime's float formatting.
        /// </summary>
        private static void ShortestDigits(double value, out string digits, out int exponent)
        {
            PefDoubleDigits.Shortest(Math.Abs(value), out digits, out exponent);
        }
    }
}
