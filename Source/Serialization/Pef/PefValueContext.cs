using System;
using System.Collections.Generic;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The state of one value conversion run: the converters, the type registry for polymorphic values, the object mapper for complex
    /// values, the entity lookup and the resource locator, and the lossy messages collected so far (plan R18). It dispatches a value to
    /// the first converter that takes its declared type, so converters can recurse through it. It holds no process state of its own.
    /// </summary>
    internal sealed class PefValueContext
    {
        private readonly List<PefMessage> messages = new List<PefMessage>();

        /// <summary>
        /// Creates a context.
        /// </summary>
        /// <param name="converters">The converters in dispatch order. See <see cref="PefValueConverters.Standard"/>.</param>
        /// <param name="registry">The type registry. Needed for polymorphic values; may be null when none occur.</param>
        /// <param name="objects">The object mapper for complex values; may be null when none occur.</param>
        /// <param name="entities">The entity lookup for entity references on read; may be null when none occur.</param>
        /// <param name="resources">The resource locator; may be null when no resource occurs.</param>
        /// <exception cref="ArgumentNullException"><paramref name="converters"/> is null.</exception>
        public PefValueContext(
            IEnumerable<IPefValueConverter> converters,
            ProcessTypeRegistry registry = null,
            IPefObjectMapper objects = null,
            IPefEntityLookup entities = null,
            IPefResourceLocator resources = null)
        {
            Converters = (converters ?? throw new ArgumentNullException(nameof(converters))).ToList().AsReadOnly();
            Registry = registry;
            Objects = objects;
            Entities = entities;
            Resources = resources;
        }

        /// <summary>
        /// The converters in dispatch order.
        /// </summary>
        public IReadOnlyList<IPefValueConverter> Converters { get; }

        /// <summary>
        /// The type registry, or null.
        /// </summary>
        public ProcessTypeRegistry Registry { get; }

        /// <summary>
        /// The object mapper, or null.
        /// </summary>
        public IPefObjectMapper Objects { get; }

        /// <summary>
        /// The entity lookup, or null.
        /// </summary>
        public IPefEntityLookup Entities { get; }

        /// <summary>
        /// The resource locator, or null.
        /// </summary>
        public IPefResourceLocator Resources { get; }

        /// <summary>
        /// The lossy messages reported so far, in order. Lossy writes are reported here and never thrown.
        /// </summary>
        public IReadOnlyList<PefMessage> Messages => messages;

        /// <summary>
        /// Converts a value of the declared type. Returns null for a null value and for a value that is left out.
        /// </summary>
        /// <exception cref="PefValueException">The value cannot be converted.</exception>
        public PefNode ToNode(object value, Type declaredType, string path)
        {
            if (declaredType == null)
            {
                throw new ArgumentNullException(nameof(declaredType));
            }

            if (value == null)
            {
                return null;
            }

            // A Unity asset (a UnityEngine.Object, such as a clip) has no pef form that holds it (plan R18, W38e). It is checked here, on the
            // runtime value and at every depth, so that no converter writes it as an empty mapping: it is reported lossy and left out, and the
            // list, mapping and member converters omit the null node as they omit any entry that is left out.
            if (value is UnityEngine.Object asset)
            {
                return PefResourceValues.ToAssetNode(asset, declaredType.Name, path, this);
            }

            return FindConverter(declaredType, path).ToNode(value, declaredType, path, this);
        }

        /// <summary>
        /// Converts a node to a value of the declared type.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="declaredType"/> is null. An absent value is not converted.</exception>
        /// <exception cref="PefValueException">The node cannot be converted.</exception>
        public object FromNode(PefNode node, Type declaredType, string path)
        {
            if (node == null)
            {
                throw new ArgumentNullException(nameof(node));
            }

            if (declaredType == null)
            {
                throw new ArgumentNullException(nameof(declaredType));
            }

            // A Unity asset member is read from its { Mime, Path } (W39), whatever converter a type of its kind would have.
            if (typeof(UnityEngine.Object).IsAssignableFrom(declaredType))
            {
                return PefResourceValues.FromAssetNode(node, declaredType, path, this);
            }

            return FindConverter(declaredType, path).FromNode(node, declaredType, path, this);
        }

        /// <summary>
        /// Reports a lossy write: the value is saved in a form that does not hold all of it (plan R18).
        /// </summary>
        /// <param name="text">What was lost.</param>
        /// <param name="path">The path of the value.</param>
        public void ReportLossy(string text, string path)
        {
            ReportMessage(PefValueConverters.LossyCode, text, path);
        }

        /// <summary>
        /// Reports a message of the value conversion with a code, such as a resource that is written under a placeholder path (W39).
        /// </summary>
        /// <param name="code">The message code.</param>
        /// <param name="text">The message text.</param>
        /// <param name="path">The path of the value.</param>
        public void ReportMessage(string code, string text, string path)
        {
            messages.Add(new PefMessage(code, text, null, path));
        }

        private IPefValueConverter FindConverter(Type declaredType, string path)
        {
            foreach (var converter in Converters)
            {
                if (converter.CanConvert(declaredType))
                {
                    return converter;
                }
            }

            throw new PefValueException(PefValueErrorKind.Unsupported, path, "No converter takes the type " + declaredType + ".");
        }
    }
}
