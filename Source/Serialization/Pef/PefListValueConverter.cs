using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts arrays, the list interfaces (<c>List</c>, <c>IList</c>, <c>IEnumerable</c> and the read-only ones) and concrete classes that
    /// implement <c>ICollection&lt;T&gt;</c> (plan task 3.6) to and from a sequence node. A null entry is left out with a lossy message, since
    /// a sequence cannot hold null (spec 11.6). Reading creates a <c>List</c> or an array of the declared element type, or an instance of the
    /// declared collection class filled with <c>Add</c> in the order of the sequence.
    /// </summary>
    /// <remarks>
    /// A collection class is written as a list only when it can be rebuilt: it is not abstract, it has a parameterless constructor and it
    /// implements exactly one <c>ICollection&lt;T&gt;</c>. A collection that cannot be rebuilt, or that has parameters of its own which a list
    /// cannot hold, is reported lossy by name and left out, so a fragment of it refuses (plan R18, W38e, W45). A dictionary has its own
    /// converter and is not taken here.
    /// </remarks>
    internal sealed class PefListValueConverter : IPefValueConverter
    {
        private const BindingFlags AnyConstructor = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            if (declaredType.IsArray)
            {
                return true;
            }

            if (declaredType.IsGenericType && IsListInterface(declaredType.GetGenericTypeDefinition()))
            {
                return true;
            }

            return IsCollectionClass(declaredType);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            Type element;
            if (IsCollectionClass(declaredType))
            {
                var problem = Unrebuildable(declaredType, out element);
                if (problem != null)
                {
                    context.ReportLossy(declaredType.Name + " cannot be written as a list, because " + problem + "; its items are left out.", path);
                    return null;
                }

                if (value.GetType() != declaredType)
                {
                    context.ReportLossy(
                        value.GetType().Name + " is written as " + declaredType.Name + ", its declared type; the runtime type is left out.", path);
                }

                var parameters = PefParameterCatalogue.Of(declaredType).Members.Select(member => member.Name).ToList();
                if (parameters.Count > 0)
                {
                    context.ReportLossy(
                        declaredType.Name + " has parameters (" + string.Join(", ", parameters) + ") that a list cannot hold; they are left out.", path);
                }
            }
            else
            {
                element = ElementType(declaredType);
            }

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
            if (IsCollectionClass(declaredType))
            {
                var problem = Unrebuildable(declaredType, out var collectionElement);
                if (problem != null)
                {
                    throw new PefValueException(PefValueErrorKind.Unsupported, path, declaredType + " cannot be read, because " + problem + ".");
                }

                var collection = Activator.CreateInstance(declaredType, AnyConstructor, null, null, null);
                var add = typeof(ICollection<>).MakeGenericType(collectionElement).GetMethod("Add");
                for (var i = 0; i < node.Count; i++)
                {
                    var item = context.FromNode(node.Items[i], collectionElement, path + "[" + i + "]");
                    add.Invoke(collection, new[] { item });
                }

                return collection;
            }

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

        private static bool IsListInterface(Type definition)
        {
            return definition == typeof(List<>)
                || definition == typeof(IList<>)
                || definition == typeof(IReadOnlyList<>)
                || definition == typeof(ICollection<>)
                || definition == typeof(IReadOnlyCollection<>)
                || definition == typeof(IEnumerable<>);
        }

        /// <summary>
        /// True for a class that implements <c>ICollection&lt;T&gt;</c> and is not a dictionary. Arrays, the list interfaces and
        /// <c>List&lt;T&gt;</c> are taken before this test, so they never reach it as a class.
        /// </summary>
        private static bool IsCollectionClass(Type declaredType)
        {
            if (!declaredType.IsClass || declaredType.IsArray || typeof(IDictionary).IsAssignableFrom(declaredType))
            {
                return false;
            }

            if (declaredType.IsGenericType && IsListInterface(declaredType.GetGenericTypeDefinition()))
            {
                return false;
            }

            return CollectionInterfaces(declaredType).Count > 0;
        }

        private static List<Type> CollectionInterfaces(Type type)
        {
            return type.GetInterfaces()
                .Where(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(ICollection<>))
                .ToList();
        }

        /// <summary>
        /// Returns why a collection class cannot be rebuilt from a list, or null when it can. The element type is set when there is one.
        /// </summary>
        private static string Unrebuildable(Type type, out Type element)
        {
            element = null;
            var interfaces = CollectionInterfaces(type);
            if (interfaces.Count != 1)
            {
                return "it implements " + interfaces.Count + " ICollection<T> interfaces, not one";
            }

            element = interfaces[0].GetGenericArguments()[0];
            if (type.IsAbstract)
            {
                return "it is abstract";
            }

            if (type.GetConstructor(AnyConstructor, null, Type.EmptyTypes, null) == null)
            {
                return "it has no parameterless constructor";
            }

            return null;
        }

        private static Type ElementType(Type declaredType)
        {
            return declaredType.IsArray ? declaredType.GetElementType() : declaredType.GetGenericArguments()[0];
        }
    }
}
