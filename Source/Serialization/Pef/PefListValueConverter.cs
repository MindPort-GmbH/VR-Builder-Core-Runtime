using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts arrays and the list interfaces (<c>List</c>, <c>IList</c>, <c>IEnumerable</c> and the read-only ones) to and from a sequence
    /// node. A null entry is left out with a lossy message, since a sequence cannot hold null (spec 11.6). Reading creates a
    /// <c>List</c> or an array of the declared element type.
    /// </summary>
    internal sealed class PefListValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            if (declaredType.IsArray)
            {
                return true;
            }

            if (!declaredType.IsGenericType)
            {
                return false;
            }

            var definition = declaredType.GetGenericTypeDefinition();
            return definition == typeof(List<>)
                || definition == typeof(IList<>)
                || definition == typeof(IReadOnlyList<>)
                || definition == typeof(ICollection<>)
                || definition == typeof(IReadOnlyCollection<>)
                || definition == typeof(IEnumerable<>);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var element = ElementType(declaredType);
            var sequence = PefNode.Sequence();
            var index = 0;
            foreach (var item in (IEnumerable)value)
            {
                var itemPath = path + "[" + index + "]";
                var node = item == null ? null : context.ToNode(item, element, itemPath);
                if (node == null)
                {
                    context.ReportLossy("An empty entry is left out of the list.", itemPath);
                }
                else
                {
                    sequence.Add(node);
                }

                index++;
            }

            return sequence;
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Sequence, path, "a list");
            var element = ElementType(declaredType);
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element));
            for (var i = 0; i < node.Count; i++)
            {
                list.Add(context.FromNode(node.Items[i], element, path + "[" + i + "]"));
            }

            if (!declaredType.IsArray)
            {
                return list;
            }

            var array = Array.CreateInstance(element, list.Count);
            list.CopyTo(array, 0);
            return array;
        }

        private static Type ElementType(Type declaredType)
        {
            return declaredType.IsArray ? declaredType.GetElementType() : declaredType.GetGenericArguments()[0];
        }
    }
}
