using System;
using System.Collections.Generic;
using VRBuilder.Core.SceneObjects;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Converts a scene reference (<see cref="ProcessSceneReferenceBase"/> and its single and multiple forms) to and from a list of GUIDs
    /// (spec 6.3). The scene objects are not process entities, so their GUIDs are plain text. An empty reference is an empty list (spec 11.6).
    /// </summary>
    internal sealed class PefRuntimeSceneReferenceValueConverter : IPefValueConverter
    {
        /// <inheritdoc />
        public bool CanConvert(Type declaredType)
        {
            return typeof(ProcessSceneReferenceBase).IsAssignableFrom(declaredType) && !declaredType.IsAbstract;
        }

        /// <inheritdoc />
        public PefNode ToNode(object value, Type declaredType, string path, PefValueContext context)
        {
            var reference = (ProcessSceneReferenceBase)value;
            var sequence = PefNode.Sequence();
            foreach (var guid in reference.Guids)
            {
                sequence.Add(PefNode.Text(guid.ToString("D").ToLowerInvariant()));
            }

            return sequence;
        }

        /// <inheritdoc />
        public object FromNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            PefValueConverters.Require(node, PefNodeKind.Sequence, path, "a list of GUIDs");
            var guids = new List<Guid>(node.Count);
            for (var i = 0; i < node.Count; i++)
            {
                var itemPath = path + "[" + i + "]";
                PefValueConverters.Require(node.Items[i], PefNodeKind.Text, itemPath, "a GUID as text");
                if (!Guid.TryParse(node.Items[i].AsText, out var guid))
                {
                    throw new PefValueException(PefValueErrorKind.WrongKind, itemPath, "'" + node.Items[i].AsText + "' is not a GUID.");
                }

                guids.Add(guid);
            }

            var constructor = declaredType.GetConstructor(new[] { typeof(IEnumerable<Guid>) });
            if (constructor == null)
            {
                throw new PefValueException(
                    PefValueErrorKind.Unsupported, path, declaredType + " has no constructor from a list of GUIDs.");
            }

            return constructor.Invoke(new object[] { guids });
        }
    }
}
