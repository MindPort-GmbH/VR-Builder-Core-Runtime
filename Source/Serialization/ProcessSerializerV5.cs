// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using VRBuilder.Core.IO;
using VRBuilder.Core.Serialization.Pef;
using VRBuilder.Core.Settings;

namespace VRBuilder.Core.Serialization
{
    /// <summary>
    /// Serializer of processes in the pef YAML format (spec "Process exchange format", version 2). A process is read from pef text, or from a v1 to v4
    /// JSON file when the first byte of the input is <c>{</c>; a process is written as pef, in canonical form. Entities other than processes (steps,
    /// chapters, manifests) still go through the V4 JSON serializer, which this serializer does not change.
    /// </summary>
    public partial class ProcessSerializerV5 : IProcessSerializer
    {
        /// <summary>
        /// The plain file name the root of a process is read and written under. The name is used in diagnostics only.
        /// </summary>
        private const string RootFileName = "process.mech.yaml";

        private static readonly object SharedRegistryLock = new object();
        private static ProcessTypeRegistry sharedRegistry;

        /// <summary>
        /// Builds the shared registry. A failure is not cached: the next call that needs the registry builds it again (plan W44c).
        /// Tests replace it to simulate a failing build.
        /// </summary>
        internal static Func<ProcessTypeRegistry> BuildSharedRegistry = BuildDefaultRegistry;

        /// <summary>
        /// The form records of the processes read from pef text, by process (spec 13.3). A save of such a process writes it in the form it was read in,
        /// so a load followed by a save without a change gives the same text (spec 13.6). The record of a save is kept for the next save.
        /// </summary>
        private static readonly ConditionalWeakTable<IProcess, PefFormRecord> Forms = new ConditionalWeakTable<IProcess, PefFormRecord>();

        private readonly ProcessTypeRegistry registry;
        private readonly Func<Guid, bool> isGroup;
        private readonly NewtonsoftJsonProcessSerializerV4 jsonSerializer = new NewtonsoftJsonProcessSerializerV4();

        /// <summary>
        /// Creates the serializer with the given registry and group test. The serializer has no public parameterless constructor on purpose:
        /// the editor's import menu discovers serializers by that constructor, and this one is wired in only by WP7 (plan W44b).
        /// </summary>
        /// <param name="registry">The type keys. Null means the keys of the loaded assemblies.</param>
        /// <param name="isGroup">Tells whether a GUID of an unlock entry names a group. Null means the scene's groups.</param>
        internal ProcessSerializerV5(ProcessTypeRegistry registry, Func<Guid, bool> isGroup)
        {
            this.registry = registry;
            this.isGroup = isGroup ?? (guid => SceneObjectGroups.Instance.GroupExists(guid));
        }

        /// <summary>
        /// The editor's locator of resources and assets (W39), used by the instance's reads and writes and by the entity cloner. Null at runtime:
        /// a resource is then read by its Path and an asset is loaded only from a Resources path.
        /// </summary>
        internal IPefResourceLocator ResourceLocator { get; set; }

        /// <inheritdoc/>
        public string Name { get; } = "YAML Importer v5";

        /// <inheritdoc/>
        public string FileFormat { get; } = "yaml";

        private ProcessTypeRegistry Registry => registry ?? GetSharedRegistry();

        /// <summary>
        /// The registry of the loaded assemblies. A successful build is cached for the domain session. A failed build throws the
        /// <see cref="ProcessTypeRegistryException"/> to the caller and caches nothing, so the next call tries again.
        /// </summary>
        private static ProcessTypeRegistry GetSharedRegistry()
        {
            lock (SharedRegistryLock)
            {
                if (sharedRegistry == null)
                {
                    sharedRegistry = BuildSharedRegistry();
                }

                return sharedRegistry;
            }
        }

        /// <summary>
        /// The default registry of the loaded assemblies, shared by the serializer and the entity cloner (plan W47). See <see cref="BuildDefaultRegistry"/>.
        /// </summary>
        internal static ProcessTypeRegistry GetDefaultRegistry()
        {
            return GetSharedRegistry();
        }

        /// <summary>
        /// Builds the tolerant registry of the loaded assemblies. Tests replace it to supply types with key problems.
        /// </summary>
        internal static Func<ProcessTypeRegistry> BuildTolerantRegistry = ProcessTypeRegistry.FromLoadedAssembliesTolerant;

        /// <summary>
        /// Builds the default registry tolerantly (plan W47): a type with a key problem is left out, and the problems are reported in one warning
        /// that names each of them. The report comes once per build, which is once per session because the result is cached. An instance of a
        /// left-out type makes a save refuse (naming it); a process file that names its key keeps it as a placeholder and saves unchanged (plan W48d).
        /// </summary>
        private static ProcessTypeRegistry BuildDefaultRegistry()
        {
            ProcessTypeRegistry built = BuildTolerantRegistry();
            if (built.LeftOut.Count > 0)
            {
                Debug.LogWarning($"{built.LeftOut.Count} type key problem(s): the types named here are left out of the process type registry. "
                    + "A save that holds an instance of one of them is refused, naming it. A process file that names the key of one of them keeps it "
                    + "as a placeholder and saves unchanged. " + string.Join(" ", built.LeftOut.Select(error => error.Message)));
            }

            return built;
        }

        /// <summary>
        /// Drops the cached registry so the next call builds it again. Tests use it.
        /// </summary>
        internal static void ForgetSharedRegistry()
        {
            lock (SharedRegistryLock)
            {
                sharedRegistry = null;
            }
        }

        /// <inheritdoc/>
        public IProcess ProcessFromByteArray(byte[] data)
        {
            if (IsJsonObject(data))
            {
                return PefJsonImport.Import(data, message => Debug.LogWarning(message));
            }

            return ProcessFromPef(RootFileName, data, name => (byte[])null);
        }

        /// <summary>
        /// Reads a process from pef text with a strict read (spec 14.2): the runtime loads a process only when it has no error. Each part the root
        /// lists is given by <paramref name="loadPart"/>, which returns null for a part that is missing (plan 7.3, R19).
        /// </summary>
        /// <param name="rootFileName">The plain file name of the root, used in diagnostics.</param>
        /// <param name="data">The bytes of the root.</param>
        /// <param name="loadPart">Returns the bytes of a part by its plain file name, or null.</param>
        internal IProcess ProcessFromPef(string rootFileName, byte[] data, Func<string, byte[]> loadPart)
        {
            // Strict: the runtime loads a process only when it has no error (spec 14.2). The editor reads leniently through its own loader.
            PefReadResult read = PefProcessReader.Read(rootFileName, data, loadPart, PefReadMode.Strict);
            if (read.HasErrors)
            {
                throw new InvalidDataException("The process does not load:" + Environment.NewLine
                    + string.Join(Environment.NewLine, read.Diagnostics.Where(diagnostic => diagnostic.IsError).Select(diagnostic => diagnostic.ToString())));
            }

            PefMappingImport import = PefProcessMapper.ToProcess(read.Document, read.FormRecord, Registry, ResourceLocator, isGroup);
            foreach (PefMessage message in import.Messages)
            {
                // A value that was left out or kept as read is named for the author (W52a).
                Debug.LogWarning(message.ToString());
            }
            if (import.Process == null)
            {
                throw new InvalidDataException("The process does not load:" + Environment.NewLine
                    + string.Join(Environment.NewLine, import.Failures.Select(failure => failure.ToString())));
            }

            foreach (PefMessage placeholder in import.Placeholders)
            {
                Debug.LogWarning(placeholder.ToString());
            }

            // The process is complete: its entities and their data get the deserialization callbacks, as V4 gets them from JSON (plan W46).
            PefSerializationCallbacks.RunDeserialized(import.Process);

            if (import.Form != null)
            {
                Remember(import.Process, import.Form);
            }

            return import.Process;
        }

        /// <inheritdoc/>
        public byte[] ProcessToByteArray(IProcess target)
        {
            Forms.TryGetValue(target, out PefFormRecord form);
            // Before any value is read for writing, the callbacks of the process and of its data run (plan W46).
            PefSerializationCallbacks.RunSerializing(target);
            PefMappingExport export = PefProcessMapper.ToDocument(target, Registry, ResourceLocator, form);
            foreach (PefMessage message in export.Messages)
            {
                Debug.LogWarning(message.ToString());
            }

            PefWriteResult written = PefProcessWriter.Write(export.Document, export.Form, RootFileName);
            if (export.Form != null)
            {
                Remember(target, export.Form);
            }

            return written.Files[written.RootFileName];
        }

        private static void Remember(IProcess process, PefFormRecord form)
        {
            Forms.Remove(process);
            Forms.Add(process, form);
        }

        /// <summary>
        /// True when the first byte after an optional UTF-8 byte order mark and white space is <c>{</c>, which is how a JSON process starts.
        /// </summary>
        private static bool IsJsonObject(byte[] data)
        {
            int index = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            for (; index < data.Length; index++)
            {
                byte value = data[index];
                if (value == ' ' || value == '\t' || value == '\r' || value == '\n')
                {
                    continue;
                }

                return value == (byte)'{';
            }

            return false;
        }

        /// <inheritdoc/>
        public byte[] EntityToByteArray(IEntity entity)
        {
            return jsonSerializer.EntityToByteArray(entity);
        }

        /// <inheritdoc/>
        public IEntity EntityFromByteArray(byte[] data)
        {
            return jsonSerializer.EntityFromByteArray(data);
        }

        /// <inheritdoc/>
        public byte[] ChapterToByteArray(IChapter chapter)
        {
            return jsonSerializer.ChapterToByteArray(chapter);
        }

        /// <inheritdoc/>
        public IChapter ChapterFromByteArray(byte[] data)
        {
            return jsonSerializer.ChapterFromByteArray(data);
        }

        /// <inheritdoc/>
        public byte[] StepToByteArray(IStep step)
        {
            return jsonSerializer.StepToByteArray(step);
        }

        /// <inheritdoc/>
        public IStep StepFromByteArray(byte[] data)
        {
            return jsonSerializer.StepFromByteArray(data);
        }

        /// <inheritdoc/>
        public byte[] ManifestToByteArray(IProcessAssetManifest manifest)
        {
            return jsonSerializer.ManifestToByteArray(manifest);
        }

        /// <inheritdoc/>
        public IProcessAssetManifest ManifestFromByteArray(byte[] data)
        {
            return jsonSerializer.ManifestFromByteArray(data);
        }
    }
}
