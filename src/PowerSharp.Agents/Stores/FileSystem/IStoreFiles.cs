// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>The few operations on files that the stores are made of. A test puts another implementation in its place, which stops at any of them.</summary>
internal interface IStoreFiles
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>Creates a directory, and those above it that are missing, for the owner only.</summary>
    void CreateDirectory(string path);

    /// <summary>Creates a file that does not exist yet, for the owner only.</summary>
    Stream CreateFile(string path);

    /// <summary>Brings what was written to a file of <see cref="CreateFile"/> to the disk.</summary>
    void FlushToDisk(Stream file);

    /// <summary>Opens a file so that it can be replaced and deleted while it is read.</summary>
    /// <exception cref="FileNotFoundException">There is no such file.</exception>
    /// <exception cref="DirectoryNotFoundException">There is no such directory.</exception>
    Stream OpenRead(string path);

    /// <summary>Gives a file another name in one step. A file that has the name is replaced.</summary>
    void MoveFile(string source, string target);

    /// <summary>Gives a directory another name in one step. No directory may have the name.</summary>
    void MoveDirectory(string source, string target);

    void DeleteFile(string path);

    /// <summary>Deletes a directory and what is in it.</summary>
    void DeleteDirectory(string path);

    /// <summary>Lists the names of the directories in a directory; none when it does not exist.</summary>
    IReadOnlyList<string> ListDirectories(string path);

    /// <summary>Lists the names of the files in a directory; none when it does not exist.</summary>
    IReadOnlyList<string> ListFiles(string path);
}
