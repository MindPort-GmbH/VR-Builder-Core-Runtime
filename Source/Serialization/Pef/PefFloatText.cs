using System;
using System.Globalization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Gives a single-precision float the double of its shortest text (spec 11.3 and decision W7): <c>0.1f</c> becomes <c>0.1</c>, so a
    /// float is written as the number a person would type. The text is culture-free and the result round-trips to the same float.
    /// </summary>
    internal static class PefFloatText
    {
        /// <summary>
        /// The double that the shortest text of a finite float reads as. Zero keeps its sign.
        /// </summary>
        public static double ToDouble(float value)
        {
            if (value == 0f)
            {
                return value;
            }

            for (var decimals = 0; decimals < 9; decimals++)
            {
                var text = value.ToString("E" + decimals, CultureInfo.InvariantCulture);
                // Parsed as double and cast, as ReadFloat does: float.Parse throws OverflowException on Mono (Unity) for text just
                // above float.MaxValue, where .NET returns infinity.
                if ((float)double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) == value)
                {
                    return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                }
            }

            return value;
        }
    }
}
