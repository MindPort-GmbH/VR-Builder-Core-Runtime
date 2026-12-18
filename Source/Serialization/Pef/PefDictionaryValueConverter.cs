using System;
using System.Collections;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts a string-keyed dictionary to and from a mapping node. A key is text, so a dictionary with another key type is
    /// unsupported. A null value is left out with a lossy message. Reading creates a <c>Dictionary</c> in the order of the mapping.
    /// </summary>
    internal sealed class PefDictionaryValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            if (!declaredType.IsGenericType)
            {
                return false;
            }

            var definition = declaredType.GetGenericTypeDefinition();
            return definition == typeof(Dictionary<,>)
                || definition == typeof(IDictionary<,>)
                || definition == typeof(IReadOnlyDictionary<,>);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var valueType = ValueType(declaredType, path);

            // The entries are read through the non-generic IDictionary, which avoids reflection on KeyValuePair (IL2CPP). The keys are
            // written in ordinal order, so a reload and a save give the same bytes whatever order the dictionary enumerates in (spec 13.1).
            if (!(value is IDictionary dictionary))
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, "the dictionary " + value.GetType() + " is not an IDictionary.");
            }

            var keys = new List<string>(dictionary.Count);
            foreach (DictionaryEntry entry in dictionary)
            {
                if (!(entry.Key is string key))
                {
                    throw new PefValueException(PefValueErrorKind.WrongKind, path, "a dictionary key is null or not text.");
                }

                keys.Add(key);
            }

            keys.Sort(StringComparer.Ordinal);
            var mapping = PefNode.Mapping();
            foreach (var key in keys)
            {
                var entryPath = path + "." + key;
                var node = context.ToNode(dictionary[key], valueType, entryPath);
                if (node == null)
                {
                    context.ReportLossy("An empty entry is left out of the mapping.", entryPath);
                }
                else
                {
                    mapping.Add(key, node);
                }
            }

            return mapping;
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Mapping, path, "a mapping");
            var valueType = ValueType(declaredType, path);
            var dictionary = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), valueType));
            for (var i = 0; i < node.Count; i++)
            {
                var key = node.Keys[i];
                dictionary[key] = context.FromNode(node.ValueAt(i), valueType, path + "." + key);
            }

            return dictionary;
        }

        private static Type ValueType(Type declaredType, string path)
        {
            var arguments = declaredType.GetGenericArguments();
            if (arguments[0] != typeof(string))
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, "a dictionary needs string keys, but the type is " + declaredType + ".");
            }

            return arguments[1];
        }
    }
}
