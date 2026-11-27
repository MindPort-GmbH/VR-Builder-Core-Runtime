// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System;

namespace VRBuilder.Core.IO
{
    /// <summary>
    /// The one resolver of stored process paths (plan 7.3). For a stored path such as <c>X/Gym.json</c> the YAML root is <c>X/Gym.mech.yaml</c>.
    /// The runtime tries that root first and falls back to the stored path (JSON through its manifest) when it does not load (plan W49).
    /// </summary>
    internal static class ProcessFileResolver
    {
        /// <summary>
        /// The suffix of a YAML (pef) process root, after the process name.
        /// </summary>
        internal const string YamlRootSuffix = ".mech.yaml";

        /// <summary>
        /// The segments that mark the process's own files (<c>Name.mech.yaml</c>, <c>Name.layout.yaml</c>, <c>Name.user.yaml</c>). A stored path
        /// that names one of them resolves to the root, so it never becomes <c>Name.mech.mech.yaml</c>.
        /// </summary>
        private static readonly string[] OwnFileSegments = { ".mech", ".layout", ".user" };

        /// <summary>
        /// The YAML root path of a stored path: the same folder, the process name and <see cref="YamlRootSuffix"/>. A path that names the
        /// mechanics, layout or user file of a process (for example <c>X/Gym.layout.yaml</c>) gives the root <c>X/Gym.mech.yaml</c>.
        /// </summary>
        /// <exception cref="ArgumentException">The path is null or empty.</exception>
        internal static string GetYamlPath(string storedPath)
        {
            if (string.IsNullOrEmpty(storedPath))
            {
                throw new ArgumentException("Given path is null or empty!");
            }

            int index = storedPath.LastIndexOf('/');
            string folder = storedPath.Substring(0, index);
            string name = CollapseOwnFileSegment(GetProcessNameFromPath(storedPath));

            return $"{folder}/{name}{YamlRootSuffix}";
        }

        /// <summary>
        /// The process name for the JSON fallback of a stored path (plan W51, task 7.3b). A stored <c>.yaml</c> path collapses its own-file
        /// segment like <see cref="GetYamlPath"/>, so <c>X/Gym.mech.yaml</c> reads <c>Gym</c> and the JSON file is <c>X/Gym.json</c>. Any other
        /// stored path (a <c>.json</c> path) keeps its name unchanged, so <c>X/Plan.user.json</c> stays <c>Plan.user</c>.
        /// </summary>
        /// <exception cref="ArgumentException">The path is null or empty.</exception>
        internal static string GetJsonProcessName(string storedPath)
        {
            if (string.IsNullOrEmpty(storedPath))
            {
                throw new ArgumentException("Given path is null or empty!");
            }

            string name = GetProcessNameFromPath(storedPath);
            if (storedPath.EndsWith(".yaml", StringComparison.Ordinal))
            {
                name = CollapseOwnFileSegment(name);
            }

            return name;
        }

        /// <summary>
        /// Removes the first own-file segment (<c>.mech</c>, <c>.layout</c>, <c>.user</c>) that ends the name, if the name is longer than it.
        /// </summary>
        private static string CollapseOwnFileSegment(string name)
        {
            foreach (string segment in OwnFileSegments)
            {
                if (name.Length > segment.Length && name.EndsWith(segment, StringComparison.Ordinal))
                {
                    return name.Substring(0, name.Length - segment.Length);
                }
            }

            return name;
        }

        /// <summary>
        /// The file name of a stored path without its last extension.
        /// </summary>
        internal static string GetProcessNameFromPath(string path)
        {
            int slashIndex = path.LastIndexOf('/');
            string fileName = path.Substring(slashIndex + 1);
            int pointIndex = fileName.LastIndexOf('.');
            fileName = fileName.Substring(0, pointIndex);

            return fileName;
        }
    }
}
