// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;

namespace PowerSharp.Mcp.Tool;

/// <summary>Reads files of the configuration, which are small. A path that leads to something endless must not take all memory.</summary>
internal static class SmallFile
{
    /// <summary>Reads a file.</summary>
    /// <exception cref="IOException">The file cannot be read or is too large.</exception>
    internal static byte[] Read(string path, int maxBytes)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] buffer = new byte[4096];
        using var content = new MemoryStream();
        for (int read; (read = stream.Read(buffer, 0, buffer.Length)) > 0;)
        {
            content.Write(buffer, 0, read);
            if (content.Length > maxBytes)
            {
                throw new IOException("The file is too large.");
            }
        }

        return content.ToArray();
    }
}
