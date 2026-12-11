using System;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The fallback for complex values: a class or an interface with parameters. The members come from the <see cref="IPefObjectMapper"/>.
    /// A value is polymorphic when its declared type is abstract or an interface, or when its runtime type differs from the declared type
    /// (spec 11.3). A polymorphic value is written as a mapping with a <c>Type</c> key that holds the registry key of its runtime type,
    /// followed by its members. Any other value is written as its members alone, and reading needs its declared type to be concrete.
    /// A member named <c>Type</c> is refused, because it would clash with the type key.
    /// </summary>
    internal sealed class PefObjectValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return (declaredType.IsClass || declaredType.IsInterface) && declaredType != typeof(object);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var runtimeType = value.GetType();
            if (context.Objects == null)
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, "no object mapper is set, so " + runtimeType + " cannot be written.");
            }

            var members = context.Objects.ToMembers(value, runtimeType, path, context);
            if (members == null || members.Kind != PefNodeKind.Mapping)
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "the object mapper returned no mapping for " + runtimeType + ".");
            }

            if (members.TryGet(PefValueConverters.TypeKey, out _))
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "a member named '" + PefValueConverters.TypeKey + "' is reserved for the type key.");
            }

            var polymorphic = declaredType.IsAbstract || declaredType.IsInterface || runtimeType != declaredType;
            if (!polymorphic)
            {
                return members;
            }

            if (context.Registry == null || !context.Registry.TryGetKey(runtimeType, out var key))
            {
                throw new PefValueException(PefValueErrorKind.NoTypeKey, path, runtimeType + " has no type key in the registry.");
            }

            var result = PefNode.Mapping();
            result.Add(PefValueConverters.TypeKey, PefNode.Text(key));
            for (var i = 0; i < members.Count; i++)
            {
                result.Add(members.Keys[i], members.ValueAt(i));
            }

            return result;
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Mapping, path, "a mapping");
            if (context.Objects == null)
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, "no object mapper is set, so " + declaredType + " cannot be read.");
            }

            var type = declaredType;
            var members = node;
            if (node.TryGet(PefValueConverters.TypeKey, out var typeNode))
            {
                PefValueConverters.Require(typeNode, PefNodeKind.Text, path, "a type key as text");
                var key = typeNode.AsText;
                if (context.Registry == null || !context.Registry.TryGetType(key, out var found))
                {
                    throw new PefValueException(PefValueErrorKind.UnknownType, path, "'" + key + "' is not a type key in the registry.");
                }

                if (!declaredType.IsAssignableFrom(found))
                {
                    throw new PefValueException(
                        PefValueErrorKind.UnknownType, path, "'" + key + "' is " + found + ", which is not a " + declaredType + ".");
                }

                type = found;
                members = WithoutTypeKey(node);
            }
            else if (declaredType.IsAbstract || declaredType.IsInterface)
            {
                throw new PefValueException(
                    PefValueErrorKind.NoTypeKey, path, "a value of " + declaredType + " needs a '" + PefValueConverters.TypeKey + "' entry.");
            }

            var instance = context.Objects.FromMembers(members, type, path, context);
            if (instance == null || !type.IsInstanceOfType(instance))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "the object mapper did not create a " + type + ".");
            }

            return instance;
        }

        private static PefNode WithoutTypeKey(PefNode node)
        {
            var copy = PefNode.Mapping();
            for (var i = 0; i < node.Count; i++)
            {
                if (node.Keys[i] != PefValueConverters.TypeKey)
                {
                    copy.Add(node.Keys[i], node.ValueAt(i));
                }
            }

            return copy;
        }
    }
}
