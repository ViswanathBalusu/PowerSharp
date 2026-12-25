// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Provenance.Verification;

/// <summary>
/// Finds the manifest store in a PDF file (spec 40 FR-ENH-161, T40.23.02). The store is the content of a stream without a filter, so its first box follows the keyword <c>stream</c>. This
/// is no PDF parser: a store that another program has compressed is noticed by the name of its relationship and reported as one that cannot be read.
/// </summary>
internal static class PdfManifest
{
    /// <summary>The relationship of the associated file, as C2PA names it.</summary>
    internal const string Relationship = "C2PA_Manifest";

    private const int BoxHeader = 8;

    private static ReadOnlySpan<byte> StreamKeyword => "stream"u8;

    /// <summary>Finds the store.</summary>
    /// <param name="file">The PDF file.</param>
    /// <param name="maxSize">The most bytes of a store.</param>
    /// <returns>What was found.</returns>
    internal static ManifestReader.Extraction Find(ReadOnlySpan<byte> file, int maxSize)
    {
        ManifestReader.Extraction found = default;
        int from = 0;
        while (file[from..].IndexOf("jumb"u8) is var next and >= 0)
        {
            int at = from + next - 4;
            from += next + 4;
            if (at < 0 || !FollowsStream(file[..at]) || !ManifestReader.IsManifestStore(file[at..]))
            {
                continue;
            }

            if (found.Location != ManifestLocation.None)
            {
                return ManifestReader.Failed(ManifestLocation.Pdf, "The file has more than one manifest store.");
            }

            uint length = BinaryPrimitives.ReadUInt32BigEndian(file[at..]);
            if (length > maxSize)
            {
                return ManifestReader.TooLarge(ManifestLocation.Pdf, length, maxSize);
            }

            if (length < BoxHeader || length > file.Length - at)
            {
                return ManifestReader.Failed(ManifestLocation.Pdf, "The length of the manifest store is wrong.");
            }

            found = new ManifestReader.Extraction(file.Slice(at, (int)length).ToArray(), ManifestLocation.Pdf, at, length, null);

            // What is inside the store is not searched.
            from = at + (int)length;
        }

        return found.Location == ManifestLocation.None && file.IndexOf("/C2PA_Manifest"u8) >= 0
            ? ManifestReader.Failed(ManifestLocation.Pdf, "The manifest of the file is compressed or damaged and cannot be read.")
            : found;
    }

    private static bool FollowsStream(ReadOnlySpan<byte> before)
    {
        if (!before.EndsWith("\n"u8))
        {
            return false;
        }

        before = before[..^1];
        return before.EndsWith("\r"u8) ? before[..^1].EndsWith(StreamKeyword) : before.EndsWith(StreamKeyword);
    }
}
