// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// The content of a package or a PDF file without what depends on the compressed bytes. Two platforms whose files differ and whose contents are the same have different deflaters
/// (FR-PKG-063, FR-PDF-391); when the contents differ, the code that wrote them does.
/// </summary>
internal static partial class DeflateNeutral
{
    /// <summary>Unpacks a file.</summary>
    /// <param name="data">The file.</param>
    /// <returns>The entries of a ZIP package with their names, the objects of a PDF file with their streams decoded, or <see langword="null"/> for a file of another kind.</returns>
    internal static byte[]? Unpack(byte[] data)
    {
        return IsZip(data) ? Zip(data) : data.AsSpan().StartsWith("%PDF-"u8) ? Pdf(data) : null;
    }

    /// <summary>Tells whether a file is a ZIP package.</summary>
    internal static bool IsZip(ReadOnlySpan<byte> data)
    {
        return data.StartsWith("PK\u0003\u0004"u8);
    }

    /// <summary>Gives the parts of a ZIP package with their unpacked content, in the order of the package.</summary>
    internal static List<(string Name, byte[] Data)> Parts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var parts = new List<(string, byte[])>(zip.Entries.Count);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            parts.Add((entry.FullName, copy.ToArray()));
        }

        return parts;
    }

    private static byte[] Zip(byte[] data)
    {
        using var output = new MemoryStream();
        foreach ((string name, byte[] content) in Parts(data))
        {
            output.Write(Encoding.UTF8.GetBytes(name));
            output.Write(content);
        }

        return output.ToArray();
    }

    // The objects from the front to the back of the file: the dictionaries without the length of their stream, and the streams without their compression. The cross-reference table holds
    // offsets, and the trailer the file identifier, so what is not an object is left out.
    private static byte[] Pdf(byte[] data)
    {
        string text = Encoding.Latin1.GetString(data);
        using var output = new MemoryStream();
        int position = 0;
        while (ObjectStart().Match(text, position) is { Success: true } start)
        {
            int end = text.IndexOf("endobj", start.Index, StringComparison.Ordinal);
            int stream = text.IndexOf("stream", start.Index, StringComparison.Ordinal);
            if (stream < 0 || (end >= 0 && end < stream))
            {
                Write(text[start.Index..(end < 0 ? text.Length : end)]);
                position = end < 0 ? text.Length : end;
                continue;
            }

            string dictionary = text[start.Index..stream];
            int first = stream + "stream".Length;
            first += text[first] == '\r' ? 2 : 1;
            Match length = StreamLength().Match(dictionary);
            int count = length.Success ? int.Parse(length.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture) : throw new InvalidDataException("A stream has no direct length: " + dictionary);
            if (!dictionary.Contains("/XRef", StringComparison.Ordinal))
            {
                Write(StreamLength().Replace(dictionary, "/Length"));
                ReadOnlySpan<byte> content = dictionary.Contains("/FlateDecode", StringComparison.Ordinal) ? Inflate(data.AsSpan(first, count)) : data.AsSpan(first, count);

                // The instance ID of the metadata is a hash of the file.
                output.Write(dictionary.Contains("/Metadata", StringComparison.Ordinal) ? Encoding.Latin1.GetBytes(InstanceId().Replace(Encoding.Latin1.GetString(content), string.Empty)) : content);
            }

            position = first + count;
        }

        return output.ToArray();

        void Write(string part)
        {
            output.Write(Encoding.Latin1.GetBytes(part));
        }
    }

    private static byte[] Inflate(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using var stream = new ZLibStream(new MemoryStream(data.ToArray()), CompressionMode.Decompress);
        stream.CopyTo(output);
        return output.ToArray();
    }

    [GeneratedRegex(@"\d+ \d+ obj\b", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectStart();

    [GeneratedRegex("<xmpMM:InstanceID>[^<]*", RegexOptions.CultureInvariant)]
    private static partial Regex InstanceId();

    // An integer that is not the number of a reference (12 0 R).
    [GeneratedRegex(@"/Length (\d+)(?! \d+ R)\b", RegexOptions.CultureInvariant)]
    private static partial Regex StreamLength();
}
