// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;

namespace PowerSharp.Generators.Reading;

/// <summary>The bytes of a file, with a count of those that were really read, because the lengths that a file gives can be wrong (T40.29.02).</summary>
/// <param name="content">The bytes.</param>
internal sealed class CountingStream(byte[] content) : MemoryStream(content, writable: false)
{
    /// <summary>Gets how many bytes were read, each as often as it was read.</summary>
    public long BytesRead { get; private set; }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = base.Read(buffer, offset, count);
        BytesRead += read;
        return read;
    }

    public override int ReadByte()
    {
        int value = base.ReadByte();
        BytesRead += value < 0 ? 0 : 1;
        return value;
    }
}
