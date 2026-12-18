using System;
using System.Numerics;
using System.Text;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Shortest decimal digits of a double, by exact integer arithmetic (Burger and Dybvig's free-format algorithm on
    /// <see cref="BigInteger"/>). It does not use the runtime's float formatting, so the result does not depend on the runtime.
    /// The digits are the fewest that read back as the same double; among equally short candidates the one closest to the
    /// exact value is taken; an exact tie takes the even last digit. The rounding interval is the exact one: its lower side
    /// is half as wide at a power of two (except for the smallest exponent), and its bounds are inclusive only when the
    /// significand is even, as the reader's round-half-even requires.
    /// </summary>
    internal static class PefDoubleDigits
    {
        private const int SignificandBits = 53;
        private const int MinExponent = -1074;
        private static readonly BigInteger Two = 2;
        private static readonly BigInteger Ten = 10;

        /// <summary>
        /// The shortest digits of a positive finite double. The value is <c>d1.d2d3... x 10^exponent</c>.
        /// </summary>
        /// <param name="value">A positive, finite double.</param>
        /// <param name="digits">The significant digits, first digit non-zero, no trailing zeros.</param>
        /// <param name="exponent">The decimal exponent of the first digit.</param>
        public static void Shortest(double value, out string digits, out int exponent)
        {
            if (!(value > 0) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), "The value must be positive and finite.");
            }

            var bits = BitConverter.DoubleToInt64Bits(value);
            var biased = (int)((bits >> 52) & 0x7FF);
            var fraction = bits & ((1L << 52) - 1);
            BigInteger f;
            int e;
            if (biased == 0)
            {
                f = fraction;
                e = MinExponent;
            }
            else
            {
                f = fraction | (1L << 52);
                e = biased - 1075;
            }

            var power2Boundary = f == BigInteger.Pow(Two, SignificandBits - 1);
            var evenSignificand = f.IsEven;

            BigInteger r;
            BigInteger s;
            BigInteger mPlus;
            BigInteger mMinus;
            if (e >= 0)
            {
                if (!power2Boundary)
                {
                    r = f * BigInteger.Pow(Two, e) * 2;
                    s = 2;
                    mPlus = BigInteger.Pow(Two, e);
                    mMinus = mPlus;
                }
                else
                {
                    r = f * BigInteger.Pow(Two, e + 1) * 2;
                    s = 4;
                    mPlus = BigInteger.Pow(Two, e + 1);
                    mMinus = BigInteger.Pow(Two, e);
                }
            }
            else
            {
                if (e == MinExponent || !power2Boundary)
                {
                    r = f * 2;
                    s = BigInteger.Pow(Two, -e) * 2;
                    mPlus = 1;
                    mMinus = 1;
                }
                else
                {
                    r = f * 4;
                    s = BigInteger.Pow(Two, -e + 1) * 2;
                    mPlus = 2;
                    mMinus = 1;
                }
            }

            // The interval is [v - mMinus/s, v + mPlus/s] in units of r/s. Scale by 10^k so that the high end is below 10^k.
            var k = (int)Math.Ceiling(Math.Log10(value));
            ScaleBy10(ref r, ref s, ref mPlus, ref mMinus, k);
            while (evenSignificand ? r + mPlus >= s : r + mPlus > s)
            {
                s *= Ten;
                k++;
            }

            while (evenSignificand ? (r + mPlus) * Ten < s : (r + mPlus) * Ten <= s)
            {
                r *= Ten;
                mPlus *= Ten;
                mMinus *= Ten;
                k--;
            }

            var builder = new StringBuilder();
            while (true)
            {
                r *= Ten;
                mPlus *= Ten;
                mMinus *= Ten;
                var digit = BigInteger.Divide(r, s);
                r -= digit * s;

                var low = evenSignificand ? r <= mMinus : r < mMinus;
                var high = evenSignificand ? r + mPlus >= s : r + mPlus > s;
                var d = (int)digit;

                if (!low && !high)
                {
                    builder.Append((char)('0' + d));
                    continue;
                }

                if (low && !high)
                {
                    builder.Append((char)('0' + d));
                }
                else if (!low && high)
                {
                    builder.Append((char)('0' + d + 1));
                }
                else
                {
                    // Both candidates lie in the interval: take the closer one; an exact tie takes the even digit.
                    var twiceR = r * 2;
                    var choose = twiceR < s ? d : twiceR > s ? d + 1 : (d % 2 == 0 ? d : d + 1);
                    builder.Append((char)('0' + choose));
                }

                break;
            }

            var text = builder.ToString();
            var trimmed = text.TrimEnd('0');
            digits = trimmed.Length == 0 ? "0" : trimmed;
            exponent = k - 1;
        }

        private static void ScaleBy10(ref BigInteger r, ref BigInteger s, ref BigInteger mPlus, ref BigInteger mMinus, int k)
        {
            if (k >= 0)
            {
                s *= BigInteger.Pow(Ten, k);
            }
            else
            {
                var factor = BigInteger.Pow(Ten, -k);
                r *= factor;
                mPlus *= factor;
                mMinus *= factor;
            }
        }
    }
}
