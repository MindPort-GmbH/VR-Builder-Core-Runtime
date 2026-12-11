using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VRBuilder.Core.EntityOwners;
using VRBuilder.Core.Serialization.NewtonsoftJson;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The JSON import of the YAML serializer V5 (plan task 5.2). Versions 1 to 4 are read here, with the same types and wrappers as their own
    /// serializers, but with two changes: a type the process does not know becomes a placeholder (plan B5, W43), and every GUID is deterministic.
    /// Chapters, steps and processes keep the GUID of their metadata; an empty or repeated one is replaced by a derived GUID (plan W16). Behaviours,
    /// conditions and transitions, which the old format gives no GUID, get one derived from their owner (plan 5.2). The source bytes are never
    /// modified: the import works on its own copy of the parsed tree.
    /// </summary>
    internal static class PefJsonImport
    {
        /// <summary>
        /// The file name that enters the derived GUIDs. A JSON file has no name of its own in the import.
        /// </summary>
        private const string DerivationFileName = "json";

        private const string V4 = "VRBuilder.Core.Serialization.NewtonsoftJsonProcessSerializerV4+";
        private const string V3 = "VRBuilder.Core.Serialization.NewtonsoftJsonProcessSerializerV3+";
        private const string V2 = "VRBuilder.Core.Serialization.ImprovedNewtonsoftJsonProcessSerializer+";

        /// <summary>
        /// The properties that hold the metadata of a step, a chapter and a process. Their <c>Guid</c> is the entity's GUID.
        /// </summary>
        private static readonly string[] MetadataProperties = { "StepMetadata", "ChapterMetadata", "ProcessMetadata" };

        /// <summary>
        /// Reads a process from JSON bytes of version 1 to 4.
        /// </summary>
        /// <param name="data">The bytes of the file. They are not changed.</param>
        /// <param name="warn">Receives one message for every placeholder and every repaired GUID.</param>
        /// <exception cref="InvalidDataException">The file holds a behaviour, condition or transition that cannot take a GUID, or one object twice.</exception>
        public static IProcess Import(byte[] data, Action<string> warn)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (warn == null)
            {
                throw new ArgumentNullException(nameof(warn));
            }

            string text = new UTF8Encoding().GetString(data);
            if (text.Length > 0 && text[0] == '﻿')
            {
                text = text.Substring(1);
            }

            JObject root = JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
            if (root == null)
            {
                throw new InvalidDataException("The JSON file is empty.");
            }

            int version = VersionOf(root);
            if (version < 1 || version > 4)
            {
                // Not a version this import knows: the V4 serializer gives the same answer it always gave.
                return new NewtonsoftJsonProcessSerializerV4().ProcessFromByteArray(data);
            }

            RepairMetadataGuids(root, warn);

            var objects = new Dictionary<string, JObject>();
            IndexObjects(root, objects);
            JsonSerializer serializer = JsonSerializer.Create(CreateSettings(objects, warn));

            IProcess process;
            using (JsonReader reader = root.CreateReader())
            {
                switch (version)
                {
                    case 4:
                        process = serializer.Deserialize<PefJsonProcessWrapper>(reader)?.GetProcess();
                        break;
                    case 3:
                    case 2:
                        process = serializer.Deserialize<PefJsonLegacyWrapper>(reader)?.GetProcess();
                        break;
                    default:
                        process = serializer.Deserialize<IProcess>(reader);
                        break;
                }
            }

            if (process == null)
            {
                throw new InvalidDataException("The JSON file holds no process.");
            }

            AssignDerivedIds(process);
            MarkPlaceholderSteps(process);
            return process;
        }

        /// <summary>
        /// Tells every step whether it holds a placeholder, as the YAML mapper does at load (plan W41a). A step that holds one refuses to start
        /// (plan W31a, W40), so a JSON load and a YAML load of the same file behave alike.
        /// </summary>
        private static void MarkPlaceholderSteps(IProcess process)
        {
            Walk(process, (owner, label, index, child) =>
            {
                if (child is Step step)
                {
                    step.HoldsPlaceholder = Step.UnknownTypeKeysOf(step.Data).Count > 0;
                }
            });
        }

        private static int VersionOf(JObject root)
        {
            JToken version = root["$serializerVersion"];
            return version != null && version.Type == JTokenType.Integer ? version.Value<int>() : 0;
        }

        private static JsonSerializerSettings CreateSettings(IReadOnlyDictionary<string, JObject> objects, Action<string> warn)
        {
            var converters = new List<JsonConverter> { new PefJsonEntityConverter(objects, warn) };
            converters.AddRange(NewtonsoftJsonProcessSerializer.ProcessSerializerSettings.Converters);
            return new JsonSerializerSettings
            {
                Converters = converters,
                PreserveReferencesHandling = PreserveReferencesHandling.All,
                ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
                SerializationBinder = new PefJsonBinder(),
                TypeNameHandling = TypeNameHandling.All,
                DateParseHandling = DateParseHandling.None
            };
        }

        /// <summary>
        /// Gives every chapter, step and process of the file a GUID that is set and unique in the file (plan W16). The first occurrence of a GUID keeps
        /// it; an empty GUID, a GUID that is not a GUID and a repeated GUID are replaced by one derived from the file, in document order. The change
        /// is made to the parsed copy only.
        /// </summary>
        private static void RepairMetadataGuids(JObject root, Action<string> warn)
        {
            var candidates = new List<JObject>();
            CollectMetadata(root, candidates);

            var taken = new HashSet<Guid>();
            foreach (JObject metadata in candidates)
            {
                if (TryGuid(metadata, out Guid guid) && guid != Guid.Empty)
                {
                    taken.Add(guid);
                }
            }

            var seen = new HashSet<Guid>();
            for (int index = 0; index < candidates.Count; index++)
            {
                JObject metadata = candidates[index];
                if (TryGuid(metadata, out Guid guid) && guid != Guid.Empty && seen.Add(guid))
                {
                    continue;
                }

                string original = metadata["Guid"]?.ToString() ?? "";
                Guid fresh = PefDeterministicGuid.CreateUnique(original, DerivationFileName, "metadata[" + index + "]", 0, taken);
                taken.Add(fresh);
                seen.Add(fresh);
                metadata["Guid"] = fresh.ToString("D");
                warn("The GUID \"" + original + "\" of a step, chapter or process is empty or repeated in the file; it is given the GUID " + fresh.ToString("D") + ".");
            }
        }

        private static bool TryGuid(JObject metadata, out Guid guid)
        {
            return Guid.TryParse(metadata["Guid"]?.ToString() ?? "", out guid);
        }

        /// <summary>
        /// Collects the metadata objects of the entities in document order. References (<c>$ref</c>) and transition or sub-chapter step references are not
        /// entities of their own and are skipped. Recursion follows the JSON nesting, which Newtonsoft limits.
        /// </summary>
        private static void CollectMetadata(JToken token, List<JObject> candidates)
        {
            if (token is JArray array)
            {
                foreach (JToken item in array)
                {
                    CollectMetadata(item, candidates);
                }

                return;
            }

            if (!(token is JObject item2) || item2["$ref"] != null)
            {
                return;
            }

            bool isStepReference = (item2["$type"]?.ToString() ?? "").Contains("StepRef");
            if (!isStepReference)
            {
                foreach (string property in MetadataProperties)
                {
                    if (item2[property] is JObject metadata && metadata["$ref"] == null)
                    {
                        candidates.Add(metadata);
                        break;
                    }
                }
            }

            foreach (JProperty property in item2.Properties())
            {
                CollectMetadata(property.Value, candidates);
            }
        }

        /// <summary>
        /// Maps the <c>$id</c> of every object to the object, for the references inside placeholder data. The first object with an id keeps it.
        /// </summary>
        private static void IndexObjects(JToken token, Dictionary<string, JObject> objects)
        {
            if (token is JArray array)
            {
                foreach (JToken item in array)
                {
                    IndexObjects(item, objects);
                }

                return;
            }

            if (token is JObject item2)
            {
                JToken identity = item2["$id"];
                if (identity != null && !objects.ContainsKey(identity.ToString()))
                {
                    objects.Add(identity.ToString(), item2);
                }

                foreach (JProperty property in item2.Properties())
                {
                    IndexObjects(property.Value, objects);
                }
            }
        }

        /// <summary>
        /// Gives every behaviour, condition and transition a GUID derived from its owner and its place in the owner: the owner's GUID, the label and the
        /// index. Chapters and steps keep their GUIDs from the metadata. A derived GUID that is taken is hashed again, in the same order every time.
        /// </summary>
        /// <exception cref="InvalidDataException">An entity cannot take a GUID, or one object is reached twice.</exception>
        private static void AssignDerivedIds(IProcess process)
        {
            var taken = new HashSet<Guid> { process.Id };
            Walk(process, (owner, label, index, child) =>
            {
                if (child is IChapter || child is IStep)
                {
                    taken.Add(child.Id);
                }
            });

            Walk(process, (owner, label, index, child) =>
            {
                if (child is IChapter || child is IStep)
                {
                    return;
                }

                if (!(child is IRestorableEntity restorable))
                {
                    throw new InvalidDataException("A " + child.GetType().Name + " of the file cannot take a GUID, so it cannot be loaded deterministically.");
                }

                Guid id = PefDeterministicGuid.CreateUnique(owner.Id.ToString("D"), DerivationFileName, label + "[" + index + "]", 0, taken);
                taken.Add(id);
                restorable.RestoreId(id);
            });
        }

        /// <summary>
        /// Visits every child of the process, owner before child, in a fixed order. The visit gets the owner, the label of the list the child is in,
        /// the index in that list and the child. Null entries are skipped. An object that is reached a second time is refused: the same instance in two
        /// places would be written twice.
        /// </summary>
        private static void Walk(IProcess process, Action<IEntity, string, int, IEntity> visit)
        {
            var visited = new HashSet<object>(new ReferenceComparer()) { process };
            var pending = new Stack<IEntity>();
            pending.Push(process);
            while (pending.Count > 0)
            {
                IEntity owner = pending.Pop();
                foreach ((string label, int index, IEntity child) in ChildrenOf(owner))
                {
                    if (child == null)
                    {
                        continue;
                    }

                    if (!visited.Add(child))
                    {
                        throw new InvalidDataException("The file holds one " + child.GetType().Name + " in two places (a JSON reference), which cannot be loaded.");
                    }

                    visit(owner, label, index, child);
                    pending.Push(child);
                }
            }
        }

        private static IEnumerable<(string, int, IEntity)> ChildrenOf(IEntity owner)
        {
            if (owner is IProcess process)
            {
                return Indexed("chapters", process.Data.Chapters);
            }

            if (owner is IChapter chapter)
            {
                return Indexed("steps", chapter.Data.Steps);
            }

            if (owner is IStep step)
            {
                return Indexed("behaviors", step.Data.Behaviors.Data.Behaviors).Concat(Indexed("transitions", step.Data.Transitions.Data.Transitions));
            }

            if (owner is ITransition transition)
            {
                return Indexed("conditions", transition.Data.Conditions);
            }

            if (owner is IDataOwner dataOwner && dataOwner.Data is IEntityCollectionData data)
            {
                return Indexed("children", data.GetChildren());
            }

            return Enumerable.Empty<(string, int, IEntity)>();
        }

        private static IEnumerable<(string, int, IEntity)> Indexed<T>(string label, IEnumerable<T> items) where T : class, IEntity
        {
            if (items == null)
            {
                yield break;
            }

            int index = 0;
            foreach (T item in items)
            {
                yield return (label, index, item);
                index++;
            }
        }

        /// <summary>
        /// Compares objects by identity.
        /// </summary>
        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        /// <summary>
        /// Maps the type names of the wrappers of versions 2 to 4 to the classes of this file, and leaves every other name to the process binder.
        /// </summary>
        private sealed class PefJsonBinder : NewtonsoftJsonProcessSerializer.ProcessSerializationBinder
        {
            public override Type BindToType(string assemblyName, string typeName)
            {
                switch (typeName)
                {
                    case V4 + "ProcessWrapper":
                        return typeof(PefJsonProcessWrapper);
                    case V4 + "Wrapper+StepRef":
                        return typeof(PefJsonStepReference);
                    case V3 + "ProcessWrapper":
                    case V2 + "ProcessWrapper":
                        return typeof(PefJsonLegacyWrapper);
                    case V3 + "ProcessWrapper+StepRef":
                    case V2 + "ProcessWrapper+StepRef":
                        return typeof(PefJsonLegacyStepReference);
                    default:
                        return base.BindToType(assemblyName, typeName);
                }
            }
        }
    }
}
