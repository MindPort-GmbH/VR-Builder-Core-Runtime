using System;
using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Resources as <c>{ Mime, Path }</c> (spec 11.3). A resource member holds a Resources key in VR Builder, so this is not chosen by the
    /// declared type (a string): the mapper calls it for the members that are resources. An empty key means no asset and is absent.
    /// <c>Path</c> is project-relative with an extension and forward slashes, and must not start with <c>/</c> or contain <c>..</c>.
    /// </summary>
    /// <remarks>
    /// The key of a path is the part after its first <c>Resources</c> folder, without the extension (<c>Assets/Resources/Audio/Intro.mp3</c> is
    /// <c>Audio/Intro</c>). Without a locator (runtime) a read path gives its key this way, so a Resources asset loads; a write needs the editor's
    /// locator (W39, plan W50d). A key with no project file is written under <c>Assets/Resources</c> with the <c>.res</c> extension and reported:
    /// it reads back as the same key, so nothing is lost.
    /// </remarks>
    internal static class PefResourceValues
    {
        /// <summary>
        /// The key of the MIME type.
        /// </summary>
        public const string MimeKey = "Mime";

        /// <summary>
        /// The key of the project-relative path.
        /// </summary>
        public const string PathKey = "Path";

        /// <summary>
        /// The name of the folder that makes a path a Resources path.
        /// </summary>
        public const string ResourcesFolder = "Resources";

        /// <summary>
        /// The message code of a resource that the write reports but keeps (a key with no project file).
        /// </summary>
        public const string ResourceCode = "Resource";

        /// <summary>
        /// The MIME type of a file with no entry in the table.
        /// </summary>
        public const string DefaultMime = "application/octet-stream";

        private const string FallbackRoot = "Assets/" + ResourcesFolder + "/";
        private const string FallbackExtension = ".res";

        private static readonly Dictionary<string, string> MimeByExtension = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { ".mp3", "audio/mpeg" },
            { ".wav", "audio/wav" },
            { ".ogg", "audio/ogg" },
            { ".aif", "audio/aiff" },
            { ".aiff", "audio/aiff" },
            { ".mp4", "video/mp4" },
            { ".mov", "video/quicktime" },
            { ".webm", "video/webm" },
            { ".png", "image/png" },
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".gif", "image/gif" },
            { ".bmp", "image/bmp" },
            { ".txt", "text/plain" },
            { ".json", "application/json" },
            { ".xml", "application/xml" },
            { ".pdf", "application/pdf" },
        };

        /// <summary>
        /// Writes a Resources key as <c>{ Mime, Path }</c>. Null or empty gives null (absent). With a locator, a key that has no project file is
        /// written under <c>Assets/Resources</c> as <c>.res</c> and reported, so it still reads back as the key.
        /// </summary>
        /// <exception cref="PefValueException">Without a locator, or when the key's project path is not valid (UnknownResource).</exception>
        public static PefNode ToNode(string resourcesKey, string path, PefValueContext context)
        {
            if (string.IsNullOrEmpty(resourcesKey))
            {
                return null;
            }

            if (context.Resources == null)
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownResource, path,
                    "the resource '" + resourcesKey + "' cannot be located as a project file, so its Mime and Path cannot be written.");
            }

            string mime;
            string projectPath;
            if (context.Resources.TryLocate(resourcesKey, out mime, out projectPath) && !string.IsNullOrEmpty(mime))
            {
                if (!IsProjectPath(projectPath))
                {
                    throw new PefValueException(
                        PefValueErrorKind.UnknownResource, path,
                        "the project path '" + projectPath + "' of '" + resourcesKey + "' is not a relative path with an extension.");
                }

                return Mapping(mime, projectPath);
            }

            projectPath = FallbackRoot + resourcesKey + FallbackExtension;
            if (!IsProjectPath(projectPath))
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownResource, path,
                    "the resource '" + resourcesKey + "' has no project file and its key is not a valid resource path.");
            }

            context.ReportMessage(
                ResourceCode,
                "the resource '" + resourcesKey + "' has no project file; it is written as '" + projectPath + "' and reads back as the same key.",
                path);
            return Mapping(DefaultMime, projectPath);
        }

        /// <summary>
        /// Reads <c>{ Mime, Path }</c> and returns the Resources key of its path. Both keys are required, and no other key is allowed.
        /// </summary>
        /// <exception cref="PefValueException">The shape is wrong (WrongKind), or the path has no Resources key (UnknownResource).</exception>
        public static string FromNode(PefNode node, string path, PefValueContext context)
        {
            string projectPath = ReadPath(node, path);
            if (TryKeyOf(projectPath, context, out string resourcesKey))
            {
                return resourcesKey;
            }

            throw new PefValueException(PefValueErrorKind.UnknownResource, path, "Path '" + projectPath + "' has no Resources key.");
        }

        /// <summary>
        /// Writes a Unity asset as <c>{ Mime, Path }</c> (W39). Only an editor locator of assets can write it: any other value is reported
        /// lossy and left out (null), as is an asset with no project file.
        /// </summary>
        public static PefNode ToAssetNode(UnityEngine.Object asset, string name, string path, PefValueContext context)
        {
            string mime;
            string projectPath;
            if (context.Resources is IPefAssetLocator assets
                && assets.TryLocateAsset(asset, out mime, out projectPath)
                && !string.IsNullOrEmpty(mime)
                && IsProjectPath(projectPath))
            {
                return Mapping(mime, projectPath);
            }

            context.ReportLossy(
                "The asset '" + asset.name + "' (" + asset.GetType().Name + ") of " + name + " cannot be written in the pef form; it is left out.",
                path);
            return null;
        }

        /// <summary>
        /// Reads an asset from <c>{ Mime, Path }</c> as the declared type. With the editor locator the project's asset is loaded. Without it, a Resources
        /// path is loaded by its key; a path outside Resources cannot be loaded at runtime. A missing asset is reported lossy and returned as null; its reference is kept (W52a).
        /// </summary>
        /// <exception cref="PefValueException">The shape is wrong (WrongKind).</exception>
        public static UnityEngine.Object FromAssetNode(PefNode node, Type declaredType, string path, PefValueContext context)
        {
            string projectPath = ReadPath(node, path);
            if (context.Resources is IPefAssetLocator assets)
            {
                UnityEngine.Object loaded = assets.TryLoadAsset(projectPath, declaredType);
                if (loaded == null)
                {
                    context.ReportLossy("The asset '" + projectPath + "' is not in the project; the reference is kept as read and written back until a new asset is set.", path);
                }

                return loaded;
            }

            if (!TryKeyFromPath(projectPath, out string resourcesKey))
            {
                context.ReportLossy(
                    "The asset '" + projectPath + "' is not in a Resources folder, so it cannot be loaded at runtime; the reference is kept as read and written back until a new asset is set.", path);
                return null;
            }

            UnityEngine.Object resource = UnityEngine.Resources.Load(resourcesKey, declaredType);
            if (resource == null)
            {
                context.ReportLossy("The resource '" + resourcesKey + "' is not found at runtime; the reference is kept as read and written back until a new asset is set.", path);
            }

            return resource;
        }

        /// <summary>
        /// True for a project-relative path with forward slashes, no leading slash, no <c>..</c> segment and an extension on the last segment.
        /// </summary>
        public static bool IsProjectPath(string projectPath)
        {
            if (string.IsNullOrEmpty(projectPath) || projectPath[0] == '/' || projectPath.IndexOf('\\') >= 0)
            {
                return false;
            }

            var segments = projectPath.Split('/');
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment == "..")
                {
                    return false;
                }
            }

            var last = segments[segments.Length - 1];
            var dot = last.LastIndexOf('.');
            return dot > 0 && dot < last.Length - 1;
        }

        /// <summary>
        /// The Resources key of a project path (the part after the first <c>Resources</c> folder, without the extension), or false when the path is
        /// not a project path or has no such folder with a name after it.
        /// </summary>
        public static bool TryKeyFromPath(string projectPath, out string resourcesKey)
        {
            resourcesKey = null;
            if (!IsProjectPath(projectPath))
            {
                return false;
            }

            var segments = projectPath.Split('/');
            var folder = Array.IndexOf(segments, ResourcesFolder);
            if (folder < 0 || folder >= segments.Length - 1)
            {
                return false;
            }

            var last = segments[segments.Length - 1];
            var name = last.Substring(0, last.LastIndexOf('.'));
            var keyParts = new List<string>(segments.Length - folder - 1);
            for (var index = folder + 1; index < segments.Length - 1; index++)
            {
                keyParts.Add(segments[index]);
            }

            keyParts.Add(name);
            resourcesKey = string.Join("/", keyParts);
            return true;
        }

        /// <summary>
        /// The MIME type of a project path by its extension (case-insensitive), from a fixed table; <see cref="DefaultMime"/> for any other.
        /// </summary>
        public static string MimeOf(string projectPath)
        {
            var dot = projectPath == null ? -1 : projectPath.LastIndexOf('.');
            var extension = dot < 0 ? string.Empty : projectPath.Substring(dot).ToLowerInvariant();
            return MimeByExtension.TryGetValue(extension, out var mime) ? mime : DefaultMime;
        }

        private static PefNode Mapping(string mime, string projectPath)
        {
            var node = PefNode.Mapping();
            node.Add(MimeKey, PefNode.Text(mime));
            node.Add(PathKey, PefNode.Text(projectPath));
            return node;
        }

        private static bool TryKeyOf(string projectPath, PefValueContext context, out string resourcesKey)
        {
            if (context.Resources != null && context.Resources.TryResolveKey(projectPath, out resourcesKey))
            {
                return true;
            }

            return TryKeyFromPath(projectPath, out resourcesKey);
        }

        /// <summary>
        /// Checks the shape of <c>{ Mime, Path }</c> and returns its project path, which is valid.
        /// </summary>
        private static string ReadPath(PefNode node, string path)
        {
            PefValueConverters.Require(node, PefNodeKind.Mapping, path, "a resource mapping with Mime and Path");
            if (node.Count != 2
                || !node.TryGet(MimeKey, out var mimeNode)
                || !node.TryGet(PathKey, out var pathNode))
            {
                throw new PefValueException(PefValueErrorKind.WrongKind, path, "a resource needs exactly the keys Mime and Path.");
            }

            PefValueConverters.Require(mimeNode, PefNodeKind.Text, path + "." + MimeKey, "text");
            PefValueConverters.Require(pathNode, PefNodeKind.Text, path + "." + PathKey, "text");
            var projectPath = pathNode.AsText;
            if (!IsProjectPath(projectPath))
            {
                throw new PefValueException(
                    PefValueErrorKind.WrongKind, path, "Path '" + projectPath + "' is not a relative path with an extension.");
            }

            return projectPath;
        }
    }
}
