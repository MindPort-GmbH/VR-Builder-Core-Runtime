// Copyright (c) 2026 MindPort GmbH

using System.Collections.Generic;

namespace VRBuilder.Core.Serialization.Pef
{
    /// <summary>
    /// Minimal file operations used by the pef editor store and rename logic.
    /// Paths are relative to the Unity project root and use forward slashes,
    /// for example <c>Proc/Gym/Gym.mech.yaml</c>; <c>directory</c> is <c>Proc/Gym</c>.
    /// Implementations expose only data operations, no Unity API.
    /// </summary>
    public interface IPefFileSystem
    {
        /// <summary>
        /// Returns the bytes at <paramref name="path"/>, or null when no file is there.
        /// Any other I/O failure is thrown to the caller.
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <returns>The file bytes, or null if the file does not exist.</returns>
        byte[] ReadOrNull(string path);

        /// <summary>
        /// Writes <paramref name="data"/> to <paramref name="path"/>, replacing an existing file.
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <param name="data">The bytes to write.</param>
        void Write(string path, byte[] data);

        /// <summary>
        /// Writes <paramref name="data"/> only if <paramref name="path"/> does not exist yet.
        /// Returns false when the file already exists (nothing is overwritten); I/O failures are thrown.
        /// </summary>
        /// <param name="path">The new file path.</param>
        /// <param name="data">The bytes to write.</param>
        /// <returns>True if the file was created; false if it already existed.</returns>
        bool CreateNew(string path, byte[] data);

        /// <summary>
        /// Returns the plain file names directly inside <paramref name="directory"/>.
        /// Subdirectory names and nested files are not included.
        /// </summary>
        /// <param name="directory">The directory to list.</param>
        /// <returns>The names of files directly in the directory.</returns>
        IEnumerable<string> ListFileNames(string directory);

        /// <summary>
        /// Deletes the file at <paramref name="path"/> if it exists.
        /// </summary>
        /// <param name="path">The file path to delete.</param>
        void Delete(string path);

        /// <summary>
        /// Returns true when a file exists at <paramref name="path"/>.
        /// </summary>
        /// <param name="path">The file path to check.</param>
        /// <returns>True if the file exists; otherwise false.</returns>
        bool Exists(string path);

        /// <summary>
        /// Moves the file at <paramref name="source"/> to <paramref name="target"/>.
        /// Throws when the source is missing or the target already exists.
        /// </summary>
        /// <param name="source">The existing file path.</param>
        /// <param name="target">The destination file path.</param>
        void Move(string source, string target);
    }
}
