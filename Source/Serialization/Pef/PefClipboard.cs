// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using VRBuilder.Core.Serialization;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The clipboard text of the V5 serializer (plan "Clone and clipboard", W45a, W44): entities, steps and process graphs are written as pef fragments;
    /// a type without a key makes the text the V4 JSON of the entity, as the cloner falls back to JSON. Reading accepts fragment text and the JSON text
    /// of earlier versions. The editor chooses this class only when the V5 serializer is configured.
    /// </summary>
    internal static class PefClipboard
    {
        private static readonly HashSet<Type> LoggedFallbacks = new HashSet<Type>();

        /// <summary>
        /// Writes the entity as clipboard text with the default type registry. See <see cref="Write(IEntity, ProcessTypeRegistry)"/>.
        /// </summary>
        public static string Write(IEntity entity)
        {
            return WriteWith(entity, null);
        }

        /// <summary>
        /// Writes the entity as clipboard text with the default type registry and the given resource locator (W39; null is the runtime form).
        /// </summary>
        internal static string WriteWith(IEntity entity, IPefResourceLocator resources)
        {
            ProcessTypeRegistry registry;
            try
            {
                registry = ProcessSerializerV5.GetDefaultRegistry();
            }
            catch (ProcessTypeRegistryException exception)
            {
                // A registry that cannot be built sends the copy to JSON, as the cloner does (plan W47).
                LogFallback(exception);
                return Encoding.UTF8.GetString(WriteJson(entity));
            }

            return Write(entity, registry, resources);
        }

        /// <summary>
        /// Writes the entity (a process, chapter, step, transition, condition or behaviour) as fragment text. When a type of the entity has no key
        /// in <paramref name="registry"/>, the text is the V4 JSON of the entity instead (plan W45a), logged once per kind of failure.
        /// </summary>
        /// <param name="entity">The entity to write. It is not changed.</param>
        /// <param name="registry">The type keys.</param>
        public static string Write(IEntity entity, ProcessTypeRegistry registry)
        {
            return Write(entity, registry, null);
        }

        /// <summary>
        /// Writes the entity as clipboard text with the given type keys and resource locator (null is the runtime form). See
        /// <see cref="Write(IEntity, ProcessTypeRegistry)"/>.
        /// </summary>
        internal static string Write(IEntity entity, ProcessTypeRegistry registry, IPefResourceLocator resources)
        {
            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            try
            {
                return PefFragment.ToText(entity, registry, resources);
            }
            catch (Exception exception) when (IsFragmentRefusal(exception))
            {
                LogFallback(exception);
                return Encoding.UTF8.GetString(WriteJson(entity));
            }
        }

        /// <summary>
        /// Reads clipboard text with the default type registry. See <see cref="Read(string, ProcessTypeRegistry)"/>.
        /// </summary>
        public static PefFragmentResult Read(string text)
        {
            return ReadWith(text, null);
        }

        /// <summary>
        /// Reads clipboard text with the default type registry and the given resource locator (W39; null is the runtime form).
        /// </summary>
        internal static PefFragmentResult ReadWith(string text, IPefResourceLocator resources)
        {
            return Read(text, ProcessSerializerV5.GetDefaultRegistry(), resources);
        }

        /// <summary>
        /// Reads fragment text or the JSON clipboard text of earlier versions. Any failure to read is reported as an
        /// <see cref="InvalidDataException"/> that names the reason; nothing is returned for a broken text.
        /// </summary>
        /// <param name="text">The clipboard text.</param>
        /// <param name="registry">The type keys (fragment text only).</param>
        /// <exception cref="InvalidDataException">The text is neither a fragment of this version nor JSON that loads.</exception>
        public static PefFragmentResult Read(string text, ProcessTypeRegistry registry)
        {
            return Read(text, registry, null);
        }

        /// <summary>
        /// Reads clipboard text with the given type keys and resource locator (null is the runtime form). See <see cref="Read(string, ProcessTypeRegistry)"/>.
        /// </summary>
        internal static PefFragmentResult Read(string text, ProcessTypeRegistry registry, IPefResourceLocator resources)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            try
            {
                return PefFragment.FromText(text, registry, resources);
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new InvalidDataException("The clipboard text does not load: " + exception.Message, exception);
            }
        }

        /// <summary>
        /// Derives <see cref="Step.HoldsPlaceholder"/> for every step of the process from the behaviours and conditions it holds (plan W44). Called after a
        /// lone behaviour or condition is pasted or removed, so a step that now holds a placeholder refuses to start, and one that no longer does is cleared.
        /// </summary>
        public static void RefreshPlaceholderStates(IProcess process)
        {
            if (process == null)
            {
                throw new ArgumentNullException(nameof(process));
            }

            foreach (IEntity entity in PefSerializationCallbacks.GetOwnedEntities(process))
            {
                if (entity is Step step)
                {
                    step.HoldsPlaceholder = Step.UnknownTypeKeysOf(step.Data).Count > 0;
                }
            }
        }

        private static byte[] WriteJson(IEntity entity)
        {
            NewtonsoftJsonProcessSerializerV4 serializer = new NewtonsoftJsonProcessSerializerV4();
            switch (entity)
            {
                case IProcess process:
                    return serializer.ProcessToByteArray(process);
                case IChapter chapter:
                    return serializer.ChapterToByteArray(chapter);
                case IStep step:
                    return serializer.StepToByteArray(step);
                default:
                    return serializer.EntityToByteArray(entity);
            }
        }

        /// <summary>
        /// The failures that send a copy to the JSON text (the same set the cloner falls back on).
        /// </summary>
        private static bool IsFragmentRefusal(Exception exception)
        {
            return exception is MissingTypeKeyException
                || exception is PefFragmentNotExpressibleException
                || exception is PefValueException
                || exception is PefMappingException
                || exception is ProcessTypeRegistryException
                || exception is InvalidDataException
                || exception is NullReferenceException
                || exception is InvalidOperationException
                || exception is InvalidCastException
                || exception is ArgumentException
                || exception is TargetInvocationException;
        }

        /// <summary>
        /// Logs a fallback once per kind of failure. A missing type key is the expected case and is not logged (as in the cloner).
        /// </summary>
        private static void LogFallback(Exception exception)
        {
            if (exception is MissingTypeKeyException)
            {
                return;
            }

            lock (LoggedFallbacks)
            {
                if (!LoggedFallbacks.Add(exception.GetType()))
                {
                    return;
                }
            }

            Debug.LogWarning("Clipboard text was written as JSON, because its YAML fragment could not be made ("
                + exception.GetType().Name + "): " + exception.Message);
        }
    }
}
