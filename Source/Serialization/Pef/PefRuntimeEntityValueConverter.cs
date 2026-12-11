using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts a process entity reference (an <see cref="IEntity"/>, such as the chapter of <c>ExecuteChapter</c>) to and from the entity's
    /// GUID text (spec 6.2). The writer turns the text into <c>"@key"</c>, and a reader resolves it to the GUID before this converter sees it.
    /// Reading needs the entity lookup, which returns the entity object.
    /// </summary>
    internal sealed class PefRuntimeEntityValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return typeof(IEntity).IsAssignableFrom(declaredType);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var entity = (IEntity)value;
            return PefNode.Text(entity.Id.ToString("D").ToLowerInvariant());
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Text, path, "an entity GUID as text");
            if (!Guid.TryParse(node.AsText, out var id))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "'" + node.AsText + "' is not an entity GUID.");
            }

            if (context.Entities == null || !context.Entities.TryGetEntity(id, declaredType, out var entity))
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownEntity, path, "no " + declaredType.Name + " has the GUID " + id.ToString("D") + ".");
            }

            return entity;
        }
    }
}
