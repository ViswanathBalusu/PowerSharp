// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Embedding;

/// <summary>
/// Puts a signed manifest into a JPEG file: <c>APP11</c> segments with a JUMBF box behind the leading <c>APP0</c> (JFIF) and <c>APP1</c> (EXIF, XMP) segments (spec 40 FR-ENH-161,
/// T40.23.01; ISO/IEC 19566-5 annex D). A store that is too large for one segment goes on in the next ones, each of which repeats the header of the box. Everything else of the file
/// stays byte for byte what it is, and the data hash leaves out exactly the new segments.
/// </summary>
public static class JpegEmbedder
{
    private const int BoxHeader = 8;

    // The marker (2), the length (2), "JP" (2), the number of the box (2), the number of the segment (4) and the header of the box (8).
    private const int SegmentOverhead = 20;

    // The length field counts itself and not the marker.
    private const int MaxPart = ushort.MaxValue - (SegmentOverhead - 2);

    /// <summary>Signs a manifest for a JPEG file and embeds it. A manifest that the file already has becomes an ingredient of the new one.</summary>
    /// <param name="asset">The JPEG file.</param>
    /// <param name="manifest">What the manifest says. Its data hash is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The file with the manifest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> or <paramref name="signer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value, or the manifest already has a data hash.</exception>
    /// <exception cref="FormatException">The data is no JPEG file, or it has a manifest that cannot be read and so could not be kept.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static byte[] Embed(ReadOnlySpan<byte> asset, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        options ??= ProvenanceEmbeddingOptions.Default;
        options.Validate();
        ManifestReader.Extraction existing = ManifestReader.Extract(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize).OrThrow();
        byte[] rest = existing.Store is null ? asset.ToArray() : [.. asset[..(int)existing.Start], .. asset[(int)(existing.Start + existing.Length)..]];
        Layout layout = ReadLayout(rest);
        manifest = ManifestPreparation.AddExisting(manifest, existing.Store, "image/jpeg", options);
        int reserved = ManifestPreparation.Reserve(manifest, signer, 1, options);

        int start = layout.InsertAt;
        int segments = (reserved - BoxHeader + MaxPart - 1) / MaxPart;
        int length = checked(reserved - BoxHeader + (segments * SegmentOverhead));
        byte[] output = new byte[checked(rest.Length + length)];
        rest.AsSpan(0, start).CopyTo(output);
        rest.AsSpan(start).CopyTo(output.AsSpan(start + length));

        var binding = new DataHashBinding(manifest, signer, start + SegmentOverhead - BoxHeader, reserved, new DataHashBindingOptions
        {
            Exclusion = new DataHashRange(start, length),
            TimeProvider = options.TimeProvider,
            TimestampClient = options.TimestampClient,
        });
        WriteSegments(output.AsSpan(start, length), binding.Complete(output), layout.FreeInstance);
        return output;
    }

    private static void WriteSegments(Span<byte> destination, ReadOnlySpan<byte> store, ushort instance)
    {
        ReadOnlySpan<byte> header = store[..BoxHeader];
        ReadOnlySpan<byte> content = store[BoxHeader..];
        for (uint sequence = 1; !content.IsEmpty; sequence++)
        {
            ReadOnlySpan<byte> part = content[..Math.Min(content.Length, MaxPart)];
            destination[0] = 0xFF;
            destination[1] = 0xEB;
            BinaryPrimitives.WriteUInt16BigEndian(destination[2..], (ushort)(SegmentOverhead - 2 + part.Length));
            "JP"u8.CopyTo(destination[4..]);
            BinaryPrimitives.WriteUInt16BigEndian(destination[6..], instance);
            BinaryPrimitives.WriteUInt32BigEndian(destination[8..], sequence);
            header.CopyTo(destination[12..]);
            part.CopyTo(destination[SegmentOverhead..]);
            destination = destination[(SegmentOverhead + part.Length)..];
            content = content[part.Length..];
        }
    }

    // Goes over the segments before the image data.
    private static Layout ReadLayout(ReadOnlySpan<byte> image)
    {
        if (!image.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            throw new FormatException("The data is not a JPEG file.");
        }

        var instances = new HashSet<ushort>();
        int insertAt = 2;
        bool isLeading = true;
        int at = 2;
        while (at + 4 <= image.Length && image[at] == 0xFF)
        {
            byte marker = image[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            int end = at + 2 + BinaryPrimitives.ReadUInt16BigEndian(image[(at + 2)..]);
            if (end < at + 4 || end > image.Length || marker is 0xD9)
            {
                break;
            }

            if (marker == 0xDA)
            {
                for (int free = 1; free <= ushort.MaxValue; free++)
                {
                    if (!instances.Contains((ushort)free))
                    {
                        return new Layout(insertAt, (ushort)free);
                    }
                }

                throw new FormatException("The JPEG file has a JUMBF box of every number.");
            }

            isLeading &= marker is 0xE0 or 0xE1;
            if (isLeading)
            {
                insertAt = end;
            }

            if (marker == 0xEB && end - at >= 8 && image.Slice(at + 4, 2).SequenceEqual("JP"u8))
            {
                _ = instances.Add(BinaryPrimitives.ReadUInt16BigEndian(image[(at + 6)..]));
            }

            at = end;
        }

        throw new FormatException("The JPEG file is cut off: it has no image data.");
    }

    /// <summary>Where the segments go, and a number that no JUMBF box of the file has.</summary>
    private readonly record struct Layout(int InsertAt, ushort FreeInstance);
}
