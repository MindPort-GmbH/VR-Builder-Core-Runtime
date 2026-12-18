using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>float</c> and <c>double</c> to and from a float node. A float is written through its shortest text, so <c>0.1f</c> is
    /// <c>0.1</c> (see <see cref="PefFloatText"/>). A NaN or infinite value is refused (NotFinite). Reading accepts an integer node too.
    /// </summary>
    internal sealed class PefFloatValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType == typeof(float) || declaredType == typeof(double);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            if (value is float single)
            {
                return PefValueConverters.FloatNode(single, path);
            }

            return PefValueConverters.FloatNode((double)value, path);
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            if (declaredType == typeof(float))
            {
                return PefValueConverters.ReadFloat(node, path);
            }

            return PefValueConverters.ReadDouble(node, path);
        }
    }
}
