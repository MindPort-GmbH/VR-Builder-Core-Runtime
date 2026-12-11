using System;
using VRBuilder.Core.Cloning;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts an <see cref="EntityReference{TEntity}"/>, such as the chapter of <c>GoToChapter</c>, to and from the GUID text of the entity
    /// (spec 6.2). An empty reference is left out. The reference keeps the GUID alone, so no lookup is needed on read.
    /// </summary>
    internal sealed class PefRuntimeEntityReferenceValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType.IsGenericType && declaredType.GetGenericTypeDefinition() == typeof(EntityReference<>);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var id = ((EntityReference)value).ReferencedId;
            return id == Guid.Empty ? null : PefNode.Text(id.ToString("D").ToLowerInvariant());
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Text, path, "an entity GUID as text");
            if (!Guid.TryParse(node.AsText, out var id))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "'" + node.AsText + "' is not an entity GUID.");
            }

            var constructor = declaredType.GetConstructor(new[] { typeof(Guid) });
            if (constructor == null)
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, declaredType + " has no constructor from a GUID.");
            }

            return constructor.Invoke(new object[] { id });
        }
    }
}
