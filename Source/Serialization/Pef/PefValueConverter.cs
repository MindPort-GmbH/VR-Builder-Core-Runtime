using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Base for converters of one exact declared type. The declared type must equal <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">The declared type handled.</typeparam>
    internal abstract class PefValueConverter<T> : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType == typeof(T);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            return ToNodeOf((T)value, path, context);
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            return FromNodeOf(node, path, context);
        }

        /// <summary>
        /// Converts a value of type <typeparamref name="T"/>.
        /// </summary>
        protected abstract PefNode ToNodeOf(T value, string path, PefValueContext context);

        /// <summary>
        /// Converts a node to <typeparamref name="T"/>.
        /// </summary>
        protected abstract T FromNodeOf(PefNode node, string path, PefValueContext context);
    }
}
