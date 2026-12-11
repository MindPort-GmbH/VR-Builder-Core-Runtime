// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using VRBuilder.Core.Serialization.NewtonsoftJson;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The result of reading a fragment or old JSON clipboard text.
    /// </summary>
    public sealed class PefFragmentResult
    {
        /// <summary>
        /// Creates the result.
        /// </summary>
        /// <param name="entity">The entity read from the text.</param>
        /// <param name="placeholders">Messages for unknown types, or null for an empty list.</param>
        public PefFragmentResult(IEntity entity, IReadOnlyList<string> placeholders)
        {
            Entity = entity ?? throw new ArgumentNullException(nameof(entity));
            Placeholders = placeholders ?? new List<string>().AsReadOnly();
        }

        /// <summary>
        /// The entity the text holds: a process, chapter, step, transition, condition or behaviour. Its identifiers are the ones in the text.
        /// </summary>
        public IEntity Entity { get; }

        /// <summary>
        /// One message per placeholder (a behaviour or condition of an unknown type, plan 11.2). A step holding one refuses to start.
        /// </summary>
        public IReadOnlyList<string> Placeholders { get; }
    }

    /// <summary>
    /// Clipboard and clone text (plan 6.2): the internal YAML fragments with the header <c>format: vrbuilder-fragment</c>. The text of the
    /// previous JSON clipboard is still accepted when it is read.
    /// </summary>
    public static class PefFragment
    {
        /// <summary>
        /// Writes an entity as fragment text: a process, chapter, step, transition, condition or behaviour. Entities outside it are written as
        /// plain references. Nothing of the entity is changed.
        /// </summary>
        /// <param name="entity">The entity to write.</param>
        /// <param name="registry">The type keys. A type without a key refuses the write, named in the exception.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">The entity kind has no fragment form.</exception>
        /// <returns>The serialized fragment text.</returns>
        public static string ToText(IEntity entity, ProcessTypeRegistry registry)
        {
            return ToText(entity, registry, null);
        }

        /// <summary>
        /// Writes the entity as fragment text with the editor's resource locator (W39), or with the runtime form when it is null.
        /// </summary>
        internal static string ToText(IEntity entity, ProcessTypeRegistry registry, IPefResourceLocator resources)
        {
            return PefFragmentCodec.Write(entity, registry, null, out _, resources);
        }

        /// <summary>
        /// Reads fragment text, or the text of the JSON clipboard of earlier versions. The identifiers are the ones in the text; a clone needs
        /// new ones from the caller.
        /// </summary>
        /// <param name="text">The clipboard text.</param>
        /// <param name="registry">The type keys (used for fragment text only).</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="InvalidDataException">The text is neither a fragment of this version nor JSON that loads.</exception>
        /// <returns>The entity and any placeholder messages.</returns>
        public static PefFragmentResult FromText(string text, ProcessTypeRegistry registry)
        {
            return FromText(text, registry, null);
        }

        /// <summary>
        /// Reads fragment text with the editor's resource locator (W39), or with the runtime form when it is null.
        /// </summary>
        internal static PefFragmentResult FromText(string text, ProcessTypeRegistry registry, IPefResourceLocator resources)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (PefFragmentCodec.IsFragmentText(text))
            {
                IEntity entity = PefFragmentCodec.Read(text, registry, out IReadOnlyList<string> placeholders, out _, resources);
                return new PefFragmentResult(entity, placeholders);
            }

            return FromJson(text);
        }

        /// <summary>
        /// True when the text is fragment text of this format (its first line is the format header).
        /// </summary>
        /// <param name="text">The text to inspect.</param>
        /// <returns>True if the text has the fragment format header; otherwise false.</returns>
        public static bool IsFragmentText(string text)
        {
            return PefFragmentCodec.IsFragmentText(text);
        }

        /// <summary>
        /// Reads the text the JSON clipboard of earlier versions wrote: an entity, or else a process.
        /// </summary>
        private static PefFragmentResult FromJson(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            NewtonsoftJsonProcessSerializerV4 serializer = new NewtonsoftJsonProcessSerializerV4();

            try
            {
                IEntity entity = serializer.EntityFromByteArray(bytes);
                if (entity != null)
                {
                    return new PefFragmentResult(entity, null);
                }
            }
            catch (Exception)
            {
                // Not an entity: a process is tried below.
            }

            try
            {
                return new PefFragmentResult(serializer.ProcessFromByteArray(bytes), null);
            }
            catch (Exception exception)
            {
                throw new InvalidDataException("The clipboard text is neither a fragment of this version nor JSON that loads.", exception);
            }
        }
    }
}
