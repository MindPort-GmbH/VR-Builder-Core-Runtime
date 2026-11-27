// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using VRBuilder.Core.Serialization;
using VRBuilder.Core.Serialization.Pef;

namespace VRBuilder.Core.IO
{
    /// <summary>
    /// Loads a pef (V5 YAML) process from named files (plan R19): the root <c>Name.mech.yaml</c> and every part the root lists. Files are
    /// read through an async source; the pef reader takes its parts synchronously, so the parts are fetched first. Beside
    /// <see cref="IProcessAssetStrategy"/>, which keeps its public contract.
    /// </summary>
    internal static class PefNamedFileLoader
    {
        /// <summary>
        /// The most fetch rounds. The reader asks only for the parts the root lists (spec section 9.2: a part holds no parts), so the first
        /// round fetches them all and the next pass finds nothing new. The bound only makes a loop that never ends impossible.
        /// </summary>
        private const int MaxFetchRounds = 16;

        /// <summary>
        /// Loads the process whose root is the YAML root of <paramref name="storedPath"/> (plan W49). The root is read directly, with no
        /// existence probe. Returns null when the root is missing, is not pef, has any strict error, or a part it lists cannot be read, and when
        /// it is unreadable. A missing root is silent (the usual JSON project); every other reason is passed to <paramref name="log"/>. The
        /// caller then loads the JSON process. Never throws for a file problem.
        /// </summary>
        /// <param name="source">Where the files are read from.</param>
        /// <param name="storedPath">The stored process path, for example <c>X/Gym.json</c>.</param>
        /// <param name="serializer">The V5 serializer that reads the pef text.</param>
        /// <param name="log">Receives the reason when the YAML process does not load.</param>
        /// <exception cref="ArgumentException">The stored path is null or empty.</exception>
        public static async Task<IProcess> TryLoadProcessAsync(IProcessFileSource source, string storedPath, ProcessSerializerV5 serializer, Action<string> log)
        {
            string yamlPath = ProcessFileResolver.GetYamlPath(storedPath);
            int index = yamlPath.LastIndexOf('/');
            string folder = yamlPath.Substring(0, index);
            string rootName = yamlPath.Substring(index + 1);

            byte[] rootBytes;
            try
            {
                rootBytes = await source.Read(yamlPath);
            }
            catch (FileNotFoundException)
            {
                // A project without a YAML root is the usual JSON case: no warning.
                return null;
            }
            catch (Exception exception)
            {
                Report(log, $"Process file '{yamlPath}' is not used ({exception.Message}).");
                return null;
            }

            if (rootBytes == null || rootBytes.Length == 0)
            {
                // A missing file can also come back as an empty body (WebGL): no root, no warning.
                return null;
            }

            try
            {
                Func<string, byte[]> loadPart = await PrefetchPartsAsync(source, folder, rootName, rootBytes);
                return serializer.ProcessFromPef(rootName, rootBytes, loadPart);
            }
            catch (Exception exception)
            {
                Report(log, $"Process file '{yamlPath}' does not load ({exception.Message}).");
                return null;
            }
        }

        /// <summary>
        /// Passes a reason to the log action. A failing log action never stops the load: the caller falls back to JSON regardless.
        /// </summary>
        private static void Report(Action<string> log, string message)
        {
            try
            {
                log(message);
            }
            catch (Exception)
            {
                // The message is lost; the fallback is not.
            }
        }

        /// <summary>
        /// Reads the root with the pef reader to learn which parts it asks for, fetches them asynchronously, and repeats until no new name is
        /// asked for. A part that is missing or cannot be read is fetched as null, which the reader reports as <c>PartUnreadable</c>.
        /// </summary>
        /// <returns>The lookup of the fetched parts, by plain file name, for the synchronous read.</returns>
        internal static async Task<Func<string, byte[]>> PrefetchPartsAsync(IProcessFileSource source, string folder, string rootName, byte[] rootBytes)
        {
            var fetched = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            for (int round = 1; ; round++)
            {
                var missing = new List<string>();
                var asked = new HashSet<string>(StringComparer.Ordinal);

                PefProcessReader.Read(rootName, rootBytes, name =>
                {
                    if (fetched.TryGetValue(name, out byte[] known))
                    {
                        return known;
                    }

                    if (asked.Add(name))
                    {
                        missing.Add(name);
                    }

                    return null;
                }, PefReadMode.Lenient);

                if (missing.Count == 0)
                {
                    break;
                }

                if (round >= MaxFetchRounds)
                {
                    throw new InvalidOperationException($"The process asks for parts without end (after {MaxFetchRounds} rounds).");
                }

                foreach (string name in missing)
                {
                    fetched[name] = await ReadPartAsync(source, folder, name);
                }
            }

            return name => fetched.TryGetValue(name, out byte[] bytes) ? bytes : null;
        }

        /// <summary>
        /// Reads one part. No existence probe (plan W49): a failed read is a null part, which the reader reports as PartUnreadable.
        /// </summary>
        private static async Task<byte[]> ReadPartAsync(IProcessFileSource source, string folder, string name)
        {
            string path = folder.Length == 0 ? name : folder + "/" + name;

            try
            {
                return await source.Read(path);
            }
            catch (Exception)
            {
                // The reader reports a null part as PartUnreadable (spec sections 14.2 and 15).
                return null;
            }
        }
    }
}
