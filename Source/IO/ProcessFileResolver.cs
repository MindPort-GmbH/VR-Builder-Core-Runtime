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
            string name = GetProcessNameFromPath(storedPath);
            foreach (string segment in OwnFileSegments)
            {
                if (name.Length > segment.Length && name.EndsWith(segment, StringComparison.Ordinal))
                {
                    name = name.Substring(0, name.Length - segment.Length);
                    break;
                }
            }

            return $"{folder}/{name}{YamlRootSuffix}";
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
