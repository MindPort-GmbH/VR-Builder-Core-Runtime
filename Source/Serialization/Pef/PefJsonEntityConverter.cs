using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Reads a behaviour or a condition of a JSON file (plan task 5.2, spec section 11.2). When the file names a type the process does not know, or
    /// names none, the entity becomes a <see cref="FallbackBehavior"/> or <see cref="FallbackCondition"/> with the parameters of its data, the old type
    /// name in the reserved parameter (plan B5, W43) and the key of <see cref="PefUnmappedTypeKey"/>. Other objects are read as their type says. Only the
    /// declared interfaces <see cref="IBehavior"/> and <see cref="ICondition"/> are handled here, so the concrete types read as usual.
    /// </summary>
    internal sealed class PefJsonEntityConverter : JsonConverter
    {
        /// <summary>
        /// Members of the data of a placeholder that are not parameters: the name is kept apart, the metadata is dropped (plan Metadata) and the
        /// completion flag is a runtime value.
        /// </summary>
        private static readonly HashSet<string> NotParameters = new HashSet<string> { "$id", "$type", "Name", "Metadata", "IsCompleted" };

        private readonly IReadOnlyDictionary<string, JObject> objectsById;
        private readonly Action<string> warn;

        /// <param name="objectsById">The objects of the file that carry an <c>$id</c>, to resolve the references inside placeholder data.</param>
        /// <param name="warn">Receives one message for every placeholder.</param>
        public PefJsonEntityConverter(IReadOnlyDictionary<string, JObject> objectsById, Action<string> warn)
        {
            this.objectsById = objectsById ?? throw new ArgumentNullException(nameof(objectsById));
            this.warn = warn ?? throw new ArgumentNullException(nameof(warn));
        }

        /// <inheritdoc />
        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(IBehavior) || objectType == typeof(ICondition);
        }

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            throw new NotSupportedException("The JSON import does not write.");
        }

        /// <inheritdoc />
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            JToken token = JToken.Load(reader);
            if (token.Type == JTokenType.Null)
            {
                return null;
            }

            if (!(token is JObject item))
            {
                throw new JsonSerializationException("A behaviour or condition must be a JSON object, not " + token.Type + ".");
            }

            JToken reference = item["$ref"];
            if (reference != null)
            {
                return serializer.ReferenceResolver.ResolveReference(serializer, reference.ToString());
            }

            bool isCondition = objectType == typeof(ICondition);
            string typeName = item["$type"]?.ToString();
            Type type = ResolveType(typeName);
            if (type != null && objectType.IsAssignableFrom(type))
            {
                return serializer.Deserialize(item.CreateReader(), type);
            }

            IEntity placeholder = CreatePlaceholder(item, typeName, isCondition);
            JToken identity = item["$id"];
            if (identity != null)
            {
                serializer.ReferenceResolver.AddReference(serializer, identity.ToString(), placeholder);
            }

            return placeholder;
        }

        private static Type ResolveType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return null;
            }

            try
            {
                return Type.GetType(typeName, false);
            }
            catch (Exception)
            {
                // A name that the runtime cannot parse is treated as unknown.
                return null;
            }
        }

        private IEntity CreatePlaceholder(JObject item, string typeName, bool isCondition)
        {
            string kind = isCondition ? "Condition" : "Behavior";
            string key = typeName == null ? PefUnmappedTypeKey.ForMissingType(kind) : PefUnmappedTypeKey.ForTypeName(typeName);

            JObject data = item["Data"] as JObject;
            string name = data?["Name"] is JValue nameValue && nameValue.Type == JTokenType.String ? nameValue.ToString() : "";

            PefNode parameters = PefNode.Mapping();
            if (data != null)
            {
                foreach (JProperty property in data.Properties())
                {
                    if (NotParameters.Contains(property.Name) || property.Value.Type == JTokenType.Null)
                    {
                        continue;
                    }

                    parameters.Add(property.Name, PefJsonNodes.From(property.Value, objectsById));
                }
            }

            if (typeName != null)
            {
                if (parameters.TryGet(PefUnmappedTypeKey.OriginalTypeParameter, out _))
                {
                    // The data of the file holds a member with the reserved name. The member is kept, and the old type name is not recorded.
                    warn("The data of the " + kind.ToLowerInvariant() + " of type " + typeName + " has a member named " + PefUnmappedTypeKey.OriginalTypeParameter
                        + "; the old type name is not kept in the placeholder.");
                }
                else
                {
                    parameters.Add(PefUnmappedTypeKey.OriginalTypeParameter, PefNode.Text(typeName));
                }
            }

            warn("A " + kind.ToLowerInvariant() + " of type " + (typeName ?? "(no type)") + " is kept as a placeholder with key " + key
                + ". A step that holds it does not start until the type is installed.");

            if (isCondition)
            {
                var condition = new FallbackCondition(key);
                condition.Data.Name = name;
                condition.Parameters = parameters;
                return condition;
            }

            var behavior = new FallbackBehavior(key);
            behavior.Data.Name = name;
            behavior.Parameters = parameters;
            return behavior;
        }
    }

    /// <summary>
    /// Converts a JSON value of a file into a plain <see cref="PefNode"/>, for the parameters of a placeholder. Type and identity markers of typed
    /// objects are kept as keys, list wrappers become sequences, and a reference (<c>$ref</c>) is replaced by the object it names. A reference that
    /// leads back into the object being converted stays a mapping with its <c>$ref</c>, so the conversion ends. A null inside a sequence has no node,
    /// so it is written as an empty text.
    /// </summary>
    internal static class PefJsonNodes
    {
        /// <summary>
        /// The node of a JSON value.
        /// </summary>
        public static PefNode From(JToken token, IReadOnlyDictionary<string, JObject> objectsById)
        {
            return From(token, objectsById, new HashSet<string>());
        }

        private static PefNode From(JToken token, IReadOnlyDictionary<string, JObject> objectsById, HashSet<string> resolving)
        {
            switch (token.Type)
            {
                case JTokenType.Object:
                    return FromObject((JObject)token, objectsById, resolving);

                case JTokenType.Array:
                    {
                        PefNode sequence = PefNode.Sequence();
                        foreach (JToken item in (JArray)token)
                        {
                            sequence.Add(From(item, objectsById, resolving));
                        }

                        return sequence;
                    }

                case JTokenType.Boolean:
                    return PefNode.Bool((bool)token);

                case JTokenType.Integer:
                    {
                        string text = token.ToString();
                        if (long.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out long value))
                        {
                            return PefNode.Integer(value);
                        }

                        return PefNode.Float(double.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
                    }

                case JTokenType.Float:
                    return PefNode.Float((double)token);

                case JTokenType.Null:
                case JTokenType.Undefined:
                    return PefNode.Text("");

                default:
                    return PefNode.Text(token.ToString());
            }
        }

        private static PefNode FromObject(JObject item, IReadOnlyDictionary<string, JObject> objectsById, HashSet<string> resolving)
        {
            if (item["$ref"] is JValue referenceValue)
            {
                string id = referenceValue.ToString();
                if (objectsById.TryGetValue(id, out JObject target) && resolving.Add(id))
                {
                    PefNode resolved = FromObject(target, objectsById, resolving);
                    resolving.Remove(id);
                    return resolved;
                }

                PefNode reference = PefNode.Mapping();
                reference.Add("$ref", PefNode.Text(id));
                return reference;
            }

            if (item["$values"] is JArray values && item.Properties().All(property => property.Name == "$id" || property.Name == "$type" || property.Name == "$values"))
            {
                PefNode sequence = PefNode.Sequence();
                foreach (JToken value in values)
                {
                    sequence.Add(From(value, objectsById, resolving));
                }

                return sequence;
            }

            PefNode mapping = PefNode.Mapping();
            foreach (JProperty property in item.Properties())
            {
                if (property.Name == "$id" || property.Value.Type == JTokenType.Null)
                {
                    continue;
                }

                mapping.Add(property.Name, From(property.Value, objectsById, resolving));
            }

            return mapping;
        }
    }
}
