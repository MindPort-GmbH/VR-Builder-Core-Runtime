namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Resources as <c>{ Mime, Path }</c> (spec 11.3). A resource member holds a Resources key in VR Builder, so this is not chosen by the
    /// declared type (a string): the mapper calls it for the members that are resources. An empty key means no asset and is absent.
    /// <c>Path</c> is project-relative with an extension and forward slashes, and must not start with <c>/</c> or contain <c>..</c>.
    /// </summary>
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
        /// Writes a Resources key as <c>{ Mime, Path }</c>. Null or empty gives null (absent).
        /// </summary>
        /// <exception cref="PefValueException">The key cannot be located, or its project path is not a valid resource path (UnknownResource).</exception>
        public static PefNode ToNode(string resourcesKey, string path, PefValueContext context)
        {
            if (string.IsNullOrEmpty(resourcesKey))
            {
                return null;
            }

            if (context.Resources == null
                || !context.Resources.TryLocate(resourcesKey, out var mime, out var projectPath)
                || string.IsNullOrEmpty(mime))
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownResource, path,
                    "the resource '" + resourcesKey + "' cannot be located as a project file, so its Mime and Path cannot be written.");
            }

            if (!IsProjectPath(projectPath))
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownResource, path,
                    "the project path '" + projectPath + "' of '" + resourcesKey + "' is not a relative path with an extension.");
            }

            var node = PefNode.Mapping();
            node.Add(MimeKey, PefNode.Text(mime));
            node.Add(PathKey, PefNode.Text(projectPath));
            return node;
        }

        /// <summary>
        /// Reads <c>{ Mime, Path }</c> and returns the Resources key of its path. Both keys are required, and no other key is allowed.
        /// </summary>
        /// <exception cref="PefValueException">The shape is wrong (WrongKind), or the path has no Resources key (UnknownResource).</exception>
        public static string FromNode(PefNode node, string path, PefValueContext context)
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

            if (context.Resources == null || !context.Resources.TryResolveKey(projectPath, out var resourcesKey))
            {
                throw new PefValueException(
                    PefValueErrorKind.UnknownResource, path, "Path '" + projectPath + "' has no Resources key.");
            }

            return resourcesKey;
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
    }
}
