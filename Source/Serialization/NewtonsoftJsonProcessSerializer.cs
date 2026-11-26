// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using VRBuilder.Core.Behaviors;
using VRBuilder.Core.Conditions;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.IO;
using VRBuilder.Core.UI.Drawers.Metadata;
using VRBuilder.Core.Utils;

namespace VRBuilder.Core.Serialization.NewtonsoftJson
{
    /// <summary>
    /// This serializer uses NewtonsoftJson to serialize data, the outcome is a json file in the UTF-8 encoding.
    /// </summary>
    public class NewtonsoftJsonProcessSerializer : IProcessSerializer
    {
        protected virtual int Version { get; } = 1;
        private static readonly List<JsonConverter> CachedJsonConverters = CreateJsonConverters();
        private static readonly JsonSerializerSettings CachedProcessSerializerSettings = CreateSettings(CachedJsonConverters);
        private static readonly JsonSerializerSettings CachedStepSerializerSettings = CreateStepSerializerSettings();

        private static JsonSerializerSettings CreateSettings(IList<JsonConverter> converters)
        {
            return new JsonSerializerSettings
            {
                Converters = converters,
                PreserveReferencesHandling = PreserveReferencesHandling.All,
                Formatting = Formatting.Indented,
                ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
                SerializationBinder = new ProcessSerializationBinder(),
                TypeNameHandling = TypeNameHandling.All
            };
        }

        private static JsonSerializerSettings CreateStepSerializerSettings()
        {
            List<JsonConverter> converters = new List<JsonConverter> { new IndividualStepTransitionConverter() };
            converters.AddRange(CachedJsonConverters);
            return CreateSettings(converters);
        }

        /// <summary>
        /// Returns the json serializer settings used by the process deserialization.
        /// </summary>
        public static JsonSerializerSettings ProcessSerializerSettings
        {
            get { return CachedProcessSerializerSettings; }
        }

        private static JsonSerializerSettings StepSerializerSettings
        {
            get { return CachedStepSerializerSettings; }
        }

        /// <summary>
        /// Creates a list of JsonConverters via reflection. It adds all JsonConverters with the <seealso cref="NewtonsoftConverterAttribute"/>
        /// will be added by default.
        /// </summary>
        /// <returns>A list of all found JsonConverters.</returns>
        private static List<JsonConverter> CreateJsonConverters()
        {
            return ReflectionUtils.GetConcreteImplementationsOf<JsonConverter>()
                .WhichHaveAttribute<NewtonsoftConverterAttribute>()
                .OrderBy(type => type.GetAttribute<NewtonsoftConverterAttribute>().Priority)
                .Select(type => ReflectionUtils.CreateInstanceOfType(type) as JsonConverter)
                .ToList();
        }

        /// <inheritdoc/>
        public virtual string Name { get; } = "Newtonsoft Json Importer";

        /// <inheritdoc/>
        public virtual string FileFormat { get; } = "json";

        protected byte[] Serialize(IEntity entity, JsonSerializerSettings settings)
        {
            RefuseUnknownTypes(entity);

            JObject jObject = JObject.FromObject(entity, JsonSerializer.Create(settings));
            jObject.Add("$serializerVersion", Version);
            return new UTF8Encoding().GetBytes(jObject.ToString());
        }

        /// <summary>
        /// The JSON form has no form for a placeholder of an unknown type (plan W41b): its parameters would be lost, and the reload would fail. A save
        /// of a tree that holds one is refused, and the message names the keys. Nothing is written. Iterative (plan W11).
        /// </summary>
        /// <exception cref="InvalidOperationException">The tree holds a behaviour or condition of an unknown type.</exception>
        protected static void RefuseUnknownTypes(IEntity root)
        {
            var keys = new List<string>();
            var pending = new Stack<IEntity>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                IEntity current = pending.Pop();
                if (current == null)
                {
                    continue;
                }

                if (current is FallbackBehavior behavior && !keys.Contains(behavior.TypeKey))
                {
                    keys.Add(behavior.TypeKey);
                }

                if (current is FallbackCondition condition && !keys.Contains(condition.TypeKey))
                {
                    keys.Add(condition.TypeKey);
                }

                if (current is IProcess process && process.Data?.Chapters != null)
                {
                    PushAll(pending, process.Data.Chapters);
                }

                if (current is IChapter chapter && chapter.Data?.Steps != null)
                {
                    PushAll(pending, chapter.Data.Steps);
                }

                if (current is IDataOwner owner && owner.Data is IEntityCollectionData children && children.GetChildren() != null)
                {
                    PushAll(pending, children.GetChildren());
                }

                if (current is ITransition transition && transition.Data?.Conditions != null)
                {
                    PushAll(pending, transition.Data.Conditions);
                }
            }

            if (keys.Count > 0)
            {
                throw new InvalidOperationException(
                    "The process holds behaviours or conditions of unknown types (" + string.Join(", ", keys) + "). "
                    + "The JSON format cannot keep them, so the process is not saved. Save it as pef, or install the types.");
            }
        }

        private static void PushAll<T>(Stack<IEntity> pending, IEnumerable<T> items) where T : class, IEntity
        {
            foreach (T item in items)
            {
                if (item != null)
                {
                    pending.Push(item);
                }
            }
        }

        protected T Deserialize<T>(byte[] data, JsonSerializerSettings settings)
        {
            string stringData = new UTF8Encoding().GetString(data);
            return (T)JsonConvert.DeserializeObject(stringData, settings);
        }

        /// <inheritdoc/>
        public virtual byte[] ProcessToByteArray(IProcess process)
        {
            return Serialize(process, ProcessSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual IProcess ProcessFromByteArray(byte[] data)
        {
            JObject dataObject = JsonConvert.DeserializeObject<JObject>(new UTF8Encoding().GetString(data), ProcessSerializerSettings);

            // Check if process was serialized with version 1
            int version = dataObject.GetValue("$serializerVersion").ToObject<int>();
            if (version != 1)
            {
                throw new Exception($"The loaded process is serialized with a serializer version {version}, which in compatible with this serializer.");
            }

            return Deserialize<IProcess>(data, ProcessSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual byte[] StepToByteArray(IStep step)
        {
            return Serialize(step, StepSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual IStep StepFromByteArray(byte[] data)
        {
            return Deserialize<IStep>(data, StepSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual byte[] ChapterToByteArray(IChapter chapter)
        {
            return Serialize(chapter, ProcessSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual IChapter ChapterFromByteArray(byte[] data)
        {
            return Deserialize<IChapter>(data, ProcessSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual byte[] ManifestToByteArray(IProcessAssetManifest manifest)
        {
            JObject jObject = JObject.FromObject(manifest, JsonSerializer.Create(ProcessSerializerSettings));
            jObject.Add("$serializerVersion", Version);
            return new UTF8Encoding().GetBytes(jObject.ToString());
        }

        /// <inheritdoc/>
        public virtual IProcessAssetManifest ManifestFromByteArray(byte[] data)
        {
            return Deserialize<IProcessAssetManifest>(data, ProcessSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual byte[] EntityToByteArray(IEntity entity)
        {
            return Serialize(entity, ProcessSerializerSettings);
        }

        /// <inheritdoc/>
        public virtual IEntity EntityFromByteArray(byte[] data)
        {
            return Deserialize<IEntity>(data, ProcessSerializerSettings);
        }

        internal class ProcessSerializationBinder : DefaultSerializationBinder
        {
            public override Type BindToType(string assemblyName, string typeName)
            {
                if (typeName == "VRBuilder.Core.Editor.UI.Drawers.Metadata.ReorderableElementMetadata")
                {
                    return typeof(ReorderableElementMetadata);
                }

                return base.BindToType(assemblyName, typeName);
            }
        }
    }
}
