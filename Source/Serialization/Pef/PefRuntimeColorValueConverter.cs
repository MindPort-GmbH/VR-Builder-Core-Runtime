using System;
using System.Globalization;
using UnityEngine;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>Color</c> to and from <c>"#RRGGBB"</c>, or <c>"#RRGGBBAA"</c> when the alpha is not 1 (spec 11.3). The values are sRGB as
    /// stored, not premultiplied. The form holds 8 bits per channel and 0 to 1 only (plan R18): a value outside 0 to 1 is clamped and a
    /// value that is not reproduced exactly is rounded. Both are reported as lossy, never thrown. A NaN component is refused.
    /// </summary>
    internal sealed class PefRuntimeColorValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType == typeof(Color);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var color = (Color)value;
            var components = new[] { color.r, color.g, color.b, color.a };
            var names = new[] { "red", "green", "blue", "alpha" };
            for (var i = 0; i < 4; i++)
            {
                if (float.IsNaN(components[i]) || float.IsInfinity(components[i]))
                {
                    throw new PefValueException(PefValueErrorKind.NotFinite, path, "the " + names[i] + " component is NaN or infinite.");
                }
            }

            var clamped = new float[4];
            for (var i = 0; i < 4; i++)
            {
                clamped[i] = components[i];
                if (components[i] < 0f || components[i] > 1f)
                {
                    clamped[i] = Math.Min(1f, Math.Max(0f, components[i]));
                    context.ReportLossy(
                        "The " + names[i] + " component " + components[i].ToString("R", CultureInfo.InvariantCulture)
                        + " is outside 0 to 1 and is clamped. Such colors (HDR) cannot be stored in this form.",
                        path);
                }
            }

            var writeAlpha = clamped[3] != 1f;
            var text = "#" + ToHex(clamped[0]) + ToHex(clamped[1]) + ToHex(clamped[2]) + (writeAlpha ? ToHex(clamped[3]) : string.Empty);

            var decoded = Parse(text, path);
            if (decoded.r != clamped[0] || decoded.g != clamped[1] || decoded.b != clamped[2] || decoded.a != clamped[3])
            {
                context.ReportLossy("The color is stored with 8 bits per channel, so its values are rounded.", path);
            }

            return PefNode.Text(text);
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Text, path, "a color as #RRGGBB or #RRGGBBAA");
            return Parse(node.AsText, path);
        }

        private static string ToHex(float channel)
        {
            var value = (int)Math.Round(channel * 255f, MidpointRounding.AwayFromZero);
            return value.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static Color Parse(string text, string path)
        {
            if (text == null || (text.Length != 7 && text.Length != 9) || text[0] != '#')
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "'" + text + "' is not #RRGGBB or #RRGGBBAA.");
            }

            for (var i = 1; i < text.Length; i++)
            {
                if (!Uri.IsHexDigit(text[i]))
                {
                    throw new PefValueException(PefValueErrorKind.WrongKind, path, "'" + text + "' is not #RRGGBB or #RRGGBBAA.");
                }
            }

            var red = Channel(text, 1);
            var green = Channel(text, 3);
            var blue = Channel(text, 5);
            var alpha = text.Length == 9 ? Channel(text, 7) : 1f;
            return new Color(red, green, blue, alpha);
        }

        private static float Channel(string text, int start)
        {
            return Convert.ToByte(text.Substring(start, 2), 16) / 255f;
        }
    }
}
