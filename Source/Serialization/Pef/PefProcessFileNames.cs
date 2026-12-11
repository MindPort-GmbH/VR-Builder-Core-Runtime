// Copyright (c) 2026 MindPort GmbH

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// The kind of a process file offered for import (plan 7.5).
    /// </summary>
    public enum PefImportKind
    {
        /// <summary>A JSON process file.</summary>
        Json,

        /// <summary>A V5 YAML process root.</summary>
        PefRoot,

        /// <summary>Neither a JSON process file nor a V5 YAML process root.</summary>
        Unsupported
    }

    /// <summary>
    /// Pure naming rules for the files that belong to a V5 process: which file stands for the process, which names belong to it,
    /// and which files an importer copies. No file system access is performed here; callers supply existence checks.
    /// </summary>
    public static class PefProcessFileNames
    {
        private const string RootSuffix = ".mech.yaml";
        private const string JsonSuffix = ".json";
        private const string LayoutSuffix = ".layout.yaml";
        private const string UserSuffix = ".user.yaml";
        private const string PartsKey = "parts";

        private static readonly string[] OwnFileSegments = { ".mech", ".layout", ".user" };
        private static readonly char[] PathSeparators = { '/', '\\' };
        private static readonly string[] ReservedDeviceNames =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>
        /// Returns the file name a scene should store for <paramref name="name"/>. A YAML root wins whenever it exists (or neither
        /// file exists); a JSON-only process keeps its JSON name so existing scenes keep resolving.
        /// </summary>
        /// <param name="name">The process name.</param>
        /// <param name="rootExists">Whether the YAML root exists.</param>
        /// <param name="jsonExists">Whether the JSON file exists.</param>
        /// <returns>The file name to store.</returns>
        public static string StoredFileName(string name, bool rootExists, bool jsonExists)
        {
            return rootExists || jsonExists == false ? name + RootSuffix : name + JsonSuffix;
        }

        /// <summary>
        /// True when <paramref name="fileName"/> is the YAML root or the JSON file of the process in <paramref name="directoryName"/>.
        /// Layout, user and backup files, other processes and different casing do not name the process.
        /// </summary>
        /// <param name="fileName">The file path or name to check.</param>
        /// <param name="directoryName">The process directory path or name.</param>
        /// <returns>True if the file names that process; otherwise false.</returns>
        public static bool IsPefProcessFile(string fileName, string directoryName)
        {
            string file = FileNameOf(fileName);
            string directory = FileNameOf(directoryName);

            if (file.Length == 0 || directory.Length == 0)
            {
                return false;
            }

            if (file.EndsWith(RootSuffix, StringComparison.Ordinal))
            {
                return string.Equals(RootProcessName(file), directory, StringComparison.Ordinal);
            }

            if (file.EndsWith(JsonSuffix, StringComparison.Ordinal))
            {
                return string.Equals(file.Substring(0, file.Length - JsonSuffix.Length), directory, StringComparison.Ordinal);
            }

            return false;
        }

        /// <summary>
        /// Classifies a file offered for import. Only a named <c>.json</c> file and a named <c>.mech.yaml</c> root are accepted.
        /// </summary>
        /// <param name="path">The offered file path.</param>
        /// <returns>The supported import kind, or unsupported.</returns>
        public static PefImportKind ClassifyImport(string path)
        {
            string file = FileNameOf(path);

            if (file.Length > JsonSuffix.Length && file.EndsWith(JsonSuffix, StringComparison.Ordinal))
            {
                return PefImportKind.Json;
            }

            if (file.Length > RootSuffix.Length && file.EndsWith(RootSuffix, StringComparison.Ordinal))
            {
                return PefImportKind.PefRoot;
            }

            return PefImportKind.Unsupported;
        }

        /// <summary>
        /// Removes only the root suffix from a plain file name; a layout or user name is kept as it is.
        /// </summary>
        /// <param name="fileName">The file path or name.</param>
        /// <returns>The file name without the root suffix, if present.</returns>
        public static string RootProcessName(string fileName)
        {
            string file = FileNameOf(fileName);
            return file.Length > RootSuffix.Length && file.EndsWith(RootSuffix, StringComparison.Ordinal)
                ? file.Substring(0, file.Length - RootSuffix.Length)
                : file;
        }

        /// <summary>
        /// Returns the process name a stored path stands for. The own-file segments <c>.mech</c>, <c>.layout</c> and
        /// <c>.user</c> are collapsed so a stored path to one of the process's own files names the process itself.
        /// </summary>
        /// <param name="storedPath">The stored process file path.</param>
        /// <returns>The process name derived from the path.</returns>
        public static string ProcessNameOf(string storedPath)
        {
            string file = FileNameOf(storedPath);
            int point = file.LastIndexOf('.');
            string name = point > 0 ? file.Substring(0, point) : file;
            return CollapseOwnFileSegment(name);
        }

        /// <summary>
        /// True when the stored path stands for the process with <paramref name="name"/>.
        /// </summary>
        /// <param name="storedPath">The stored process file path.</param>
        /// <param name="name">The process name to compare.</param>
        /// <returns>True if the path names the process; otherwise false.</returns>
        public static bool NamesProcess(string storedPath, string name)
        {
            return string.Equals(ProcessNameOf(storedPath), name, StringComparison.Ordinal);
        }

        /// <summary>
        /// True when the process directory holds a YAML root or a JSON file for <paramref name="name"/>.
        /// </summary>
        /// <param name="directory">The process directory.</param>
        /// <param name="name">The process name.</param>
        /// <param name="exists">Checks whether a file path exists.</param>
        /// <returns>True if a root or JSON file exists; otherwise false.</returns>
        public static bool ProcessExists(string directory, string name, Func<string, bool> exists)
        {
            return exists(Combine(directory, name + RootSuffix)) || exists(Combine(directory, name + JsonSuffix));
        }

        /// <summary>
        /// Returns the file name a scene should store for <paramref name="name"/> in <paramref name="directory"/>:
        /// JSON when that is the only file there, the YAML root otherwise.
        /// </summary>
        /// <param name="directory">The process directory.</param>
        /// <param name="name">The process name.</param>
        /// <param name="exists">Checks whether a file path exists.</param>
        /// <returns>The file name to store.</returns>
        public static string StoredFileNameIn(string directory, string name, Func<string, bool> exists)
        {
            bool rootExists = exists(Combine(directory, name + RootSuffix));
            bool jsonExists = exists(Combine(directory, name + JsonSuffix));
            return StoredFileName(name, rootExists, jsonExists);
        }

        /// <summary>
        /// The file names an importer copies for a sample process, in order: the root, its layout file when present, then the
        /// decoded <c>parts</c> of the root. Returns null with <paramref name="error"/> set when a part is unsafe or missing.
        /// </summary>
        /// <param name="rootFileName">The root file name.</param>
        /// <param name="rootBytes">The root file contents.</param>
        /// <param name="exists">Checks whether a file name exists.</param>
        /// <param name="error">The refusal reason, or null on success.</param>
        /// <returns>The file names to copy, or null on failure.</returns>
        public static List<string> SampleCopyFileNames(string rootFileName, byte[] rootBytes, Func<string, bool> exists, out string error)
        {
            if (TryReadPartNames(rootBytes, out List<string> parts, out error) == false)
            {
                return null;
            }

            var copied = new List<string> { rootFileName };

            string layoutName = RootProcessName(rootFileName) + LayoutSuffix;
            if (exists(layoutName))
            {
                copied.Add(layoutName);
            }

            foreach (string part in parts)
            {
                string refusal = PartRefusal(part, rootFileName);
                if (refusal != null)
                {
                    error = refusal;
                    return null;
                }

                if (exists(part) == false)
                {
                    error = $"The part file '{part}' is missing.";
                    return null;
                }

                copied.Add(part);
            }

            return copied;
        }

        /// <summary>
        /// Reads the <c>parts</c> list of a V5 root with the spec-compliant pef YAML reader. Quoted names are decoded and
        /// scalars of another kind are refused. An absent key gives an empty list; <paramref name="error"/> is null on success.
        /// </summary>
        /// <param name="rootBytes">The root file contents.</param>
        /// <param name="parts">The decoded part names on success.</param>
        /// <param name="error">The failure reason, or null on success.</param>
        /// <returns>True if the parts list was read; otherwise false.</returns>
        public static bool TryReadPartNames(byte[] rootBytes, out List<string> parts, out string error)
        {
            parts = null;
            error = null;

            if (rootBytes == null)
            {
                error = "The root file has no bytes.";
                return false;
            }

            PefNode root;
            try
            {
                root = PefYamlReader.Read(rootBytes);
            }
            catch (PefSyntaxException exception)
            {
                error = exception.Message;
                return false;
            }

            if (root == null || root.Kind != PefNodeKind.Mapping)
            {
                error = "The root does not hold a mapping.";
                return false;
            }

            parts = new List<string>();
            if (root.TryGet(PartsKey, out PefNode list) == false)
            {
                return true;
            }

            if (list.Kind != PefNodeKind.Sequence)
            {
                parts = null;
                error = "The 'parts' entry is not a list.";
                return false;
            }

            for (int i = 0; i < list.Items.Count; i++)
            {
                PefNode item = list.Items[i];
                if (item.Kind != PefNodeKind.Text)
                {
                    parts = null;
                    error = $"The part at index {i} is not a file name.";
                    return false;
                }

                parts.Add(item.AsText);
            }

            return true;
        }

        private static string PartRefusal(string part, string rootFileName)
        {
            if (string.IsNullOrEmpty(part))
            {
                return "A part file name is empty.";
            }

            if (part.IndexOfAny(PathSeparators) >= 0)
            {
                return $"The part file '{part}' is not a plain file name.";
            }

            if (string.Equals(part, rootFileName, StringComparison.OrdinalIgnoreCase))
            {
                return $"The part file '{part}' is the root file.";
            }

            if (part.EndsWith(UserSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return $"The part file '{part}' is a user file.";
            }

            if (part.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) == false
                && part.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == false)
            {
                return $"The part file '{part}' is not a text file.";
            }

            if (IsBackupFileName(part))
            {
                return $"The part file '{part}' is a backup file.";
            }

            return null;
        }

        /// <summary>
        /// True when <paramref name="fileName"/> is a numbered backup: <c>.bak</c> and at least one digit at the very end of the name,
        /// for example <c>Gym.mech.yaml.bak1</c>. A name that merely contains <c>.bak</c>, like <c>Shop.bakery.mech.yaml</c>, is not one.
        /// </summary>
        /// <param name="fileName">The file name to check.</param>
        /// <returns>True if the name ends in a numbered backup suffix; otherwise false.</returns>
        public static bool IsBackupFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return false;
            }

            int point = fileName.LastIndexOf('.');
            if (point < 0 || point == fileName.Length - 1)
            {
                return false;
            }

            string segment = fileName.Substring(point + 1);
            if (segment.Length <= 3 || segment.StartsWith("bak", StringComparison.OrdinalIgnoreCase) == false)
            {
                return false;
            }

            for (int i = 3; i < segment.Length; i++)
            {
                if (char.IsDigit(segment[i]) == false)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Returns why <paramref name="name"/> cannot name a process folder and its files, or null when it can. The name becomes a
        /// path segment, so separators, <c>.</c> and <c>..</c>, invalid file name characters and Windows device names are refused.
        /// </summary>
        /// <param name="name">The proposed process name.</param>
        /// <returns>The refusal reason, or null if the name is usable.</returns>
        public static string ProcessNameRefusal(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "The process name is empty.";
            }

            char[] invalid = Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':' }).ToArray();
            int index = name.IndexOfAny(invalid);
            if (index >= 0)
            {
                return $"The process name '{name}' contains the invalid character '{name[index]}'.";
            }

            if (name == "." || name == ".." || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal))
            {
                return $"The process name '{name}' is not a usable folder name.";
            }

            string stem = name.Split('.')[0];
            if (ReservedDeviceNames.Any(reserved => string.Equals(reserved, stem, StringComparison.OrdinalIgnoreCase)))
            {
                return $"The process name '{name}' is a reserved device name on Windows.";
            }

            return null;
        }

        /// <summary>
        /// Returns <paramref name="name"/> when <paramref name="taken"/> says no process uses it; otherwise the first of
        /// "name 1", "name 2", ... that is free.
        /// </summary>
        /// <param name="name">The preferred process name.</param>
        /// <param name="taken">Checks whether a name is already in use.</param>
        /// <returns>The preferred name or the first available numbered variant.</returns>
        public static string FreeProcessName(string name, Func<string, bool> taken)
        {
            if (taken == null) throw new ArgumentNullException(nameof(taken));

            if (taken(name) == false)
            {
                return name;
            }

            for (int counter = 1; ; counter++)
            {
                string candidate = name + " " + counter;
                if (taken(candidate) == false)
                {
                    return candidate;
                }
            }
        }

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

        private static string Combine(string directory, string fileName)
        {
            return (directory ?? string.Empty).TrimEnd(PathSeparators) + "/" + fileName;
        }

        private static string FileNameOf(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            return path.Substring(path.LastIndexOfAny(PathSeparators) + 1);
        }
    }
}
