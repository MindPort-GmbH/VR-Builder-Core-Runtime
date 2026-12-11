// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Threading.Tasks;
using VRBuilder.Core.Serialization;

namespace VRBuilder.Core.IO
{
    /// <summary>
    /// The runtime load order of a stored process path (plan W49, on every platform): the YAML root is tried first and wins when it loads;
    /// otherwise the JSON process is loaded by the given loader, unchanged. The file source and the JSON loader are injected, so the order
    /// can be tested without StreamingAssets.
    /// </summary>
    internal static class ProcessLoadOrder
    {
        /// <summary>
        /// Loads the process at <paramref name="storedPath"/>.
        /// </summary>
        /// <param name="source">Where the files are read from.</param>
        /// <param name="storedPath">The stored process path, for example <c>X/Gym.json</c>.</param>
        /// <param name="serializer">The V5 serializer for the YAML root.</param>
        /// <param name="loadJson">Loads the JSON process of the path (V4 through its manifest). Its errors are the caller's, as before.</param>
        /// <param name="log">Receives the reason when the YAML root does not load.</param>
        /// <exception cref="ArgumentException">The stored path is null or empty.</exception>
        public static async Task<IProcess> LoadAsync(IProcessFileSource source, string storedPath, ProcessSerializerV5 serializer, Func<Task<IProcess>> loadJson, Action<string> log)
        {
            if (string.IsNullOrEmpty(storedPath))
            {
                throw new ArgumentException("Given path is null or empty!");
            }

            IProcess yamlProcess = await PefNamedFileLoader.TryLoadProcessAsync(source, storedPath, serializer, log);
            if (yamlProcess != null)
            {
                return yamlProcess;
            }

            return await loadJson();
        }
    }
}
