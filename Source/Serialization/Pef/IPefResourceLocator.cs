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

    /// <summary>
    /// The editor's locator of Unity assets (W39): a <c>UnityEngine.Object</c> member is written as <c>{ Mime, Path }</c> from its asset path and
    /// read back from it. A runtime has no such locator; there a Resources path is loaded by its key (see <see cref="PefResourceValues"/>).
    /// </summary>
    internal interface IPefAssetLocator : IPefResourceLocator
    {
        /// <summary>
        /// Finds the project file of an asset. False for an asset with no project file (a scene object, a sub-asset, a runtime object).
        /// </summary>
        /// <param name="asset">The asset.</param>
        /// <param name="mime">The MIME type of the file.</param>
        /// <param name="projectPath">The project-relative path with extension and forward slashes.</param>
        bool TryLocateAsset(UnityEngine.Object asset, out string mime, out string projectPath);

        /// <summary>
        /// Loads the asset at a project path as the declared type. Null when the project has no such asset.
        /// </summary>
        /// <param name="projectPath">The project-relative path with extension and forward slashes.</param>
        /// <param name="declaredType">The type of the member.</param>
        UnityEngine.Object TryLoadAsset(string projectPath, System.Type declaredType);
    }
}
