using System;
using UnityEngine;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts <c>Vector2</c>, <c>Vector3</c> and <c>Vector4</c> to and from a list of 2, 3 or 4 numbers (spec 11.3). Each component is a
    /// float, written through its shortest text. Used for values, not for places (spec 11.5).
    /// </summary>
    internal sealed class PefRuntimeVectorValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return declaredType == typeof(Vector2) || declaredType == typeof(Vector3) || declaredType == typeof(Vector4);
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            float[] components;
            if (value is Vector2 vector2)
            {
                components = new[] { vector2.x, vector2.y };
            }
            else if (value is Vector3 vector3)
            {
                components = new[] { vector3.x, vector3.y, vector3.z };
            }
            else
            {
                var vector4 = (Vector4)value;
                components = new[] { vector4.x, vector4.y, vector4.z, vector4.w };
            }

            var sequence = PefNode.Sequence();
            for (var i = 0; i < components.Length; i++)
            {
                sequence.Add(PefValueConverters.FloatNode(components[i], path + "[" + i + "]"));
            }

            return sequence;
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            var size = declaredType == typeof(Vector2) ? 2 : declaredType == typeof(Vector3) ? 3 : 4;
            PefValueConverters.Require(node, PefNodeKind.Sequence, path, "a list of " + size + " numbers");
            if (node.Count != size)
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "a " + declaredType.Name + " needs " + size + " numbers, found " + node.Count + ".");
            }

            var parts = new float[size];
            for (var i = 0; i < size; i++)
            {
                parts[i] = PefValueConverters.ReadFloat(node.Items[i], path + "[" + i + "]");
            }

            if (size == 2)
            {
                return new Vector2(parts[0], parts[1]);
            }

            if (size == 3)
            {
                return new Vector3(parts[0], parts[1], parts[2]);
            }

            return new Vector4(parts[0], parts[1], parts[2], parts[3]);
        }
    }
}
