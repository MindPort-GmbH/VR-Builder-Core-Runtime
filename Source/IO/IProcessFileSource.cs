// Copyright (c) 2013-2019 Innoactive GmbH
// Licensed under the Apache License, Version 2.0
// Modifications copyright (c) 2021-2026 MindPort GmbH

using System.Threading.Tasks;

namespace VRBuilder.Core.IO
{
    /// <summary>
    /// Asynchronous access to process files by their relative path (under StreamingAssets or the persistent data folder). The runtime uses
    /// <see cref="FileManagerProcessFileSource"/>; tests supply an in-memory source. There is no existence check: a file is loaded by reading it
    /// and a failed read is the answer (plan W49, WebGL included).
    /// </summary>
    internal interface IProcessFileSource
    {
        /// <summary>
        /// Returns the bytes of the file at the relative path. Throws when the file cannot be read.
        /// </summary>
        Task<byte[]> Read(string filePath);
    }

    /// <summary>
    /// The runtime process file source: <see cref="FileManager"/> on every platform, including WebGL.
    /// </summary>
    internal sealed class FileManagerProcessFileSource : IProcessFileSource
    {
        /// <inheritdoc/>
        public Task<byte[]> Read(string filePath)
        {
            return FileManager.Read(filePath);
        }
    }
}
