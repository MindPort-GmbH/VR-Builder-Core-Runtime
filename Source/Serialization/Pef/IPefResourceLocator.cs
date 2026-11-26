namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Translates between a Resources key, as VR Builder holds it (for example <c>Audio/MyFile</c>), and a project file (spec 11.3): the
    /// MIME type and the project-relative path with extension and forward slashes, for example <c>Assets/Resources/Audio/MyFile.mp3</c>.
    /// The implementation needs the asset database of the editor; a runtime without it cannot locate resources.
    /// </summary>
    internal interface IPefResourceLocator
    {
        /// <summary>
        /// Finds the project file of a Resources key.
        /// </summary>
        /// <param name="resourcesKey">The Resources key, without extension.</param>
        /// <param name="mime">The MIME type, for example <c>audio/mpeg</c>.</param>
        /// <param name="projectPath">The project-relative path with extension and forward slashes.</param>
        bool TryLocate(string resourcesKey, out string mime, out string projectPath);

        /// <summary>
        /// Finds the Resources key of a project file.
        /// </summary>
        /// <param name="projectPath">The project-relative path with extension and forward slashes.</param>
        /// <param name="resourcesKey">The Resources key, without extension.</param>
        bool TryResolveKey(string projectPath, out string resourcesKey);
    }
}
