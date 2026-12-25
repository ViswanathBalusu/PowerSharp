// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Embedding;

/// <summary>
/// Puts a signed manifest into a PNG file: a <c>caBX</c> chunk directly behind <c>IHDR</c> and so before the first <c>IDAT</c> (spec 40 FR-ENH-161, T40.23.01). All other chunks stay
/// byte for byte what they are, and the data hash leaves out exactly the new chunk.
/// </summary>
public static class PngEmbedder
{
    private const int HeaderEnd = 8 + 12 + 13;
    private const int ChunkOverhead = 12;

    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Signs a manifest for a PNG file and embeds it. A manifest that the file already has becomes an ingredient of the new one.</summary>
    /// <param name="asset">The PNG file.</param>
    /// <param name="manifest">What the manifest says. Its data hash is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The file with the manifest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> or <paramref name="signer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value, or the manifest already has a data hash.</exception>
    /// <exception cref="FormatException">The data is no complete PNG file, or it has a manifest that cannot be read and so could not be kept.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static byte[] Embed(ReadOnlySpan<byte> asset, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        options ??= ProvenanceEmbeddingOptions.Default;
        options.Validate();
        CheckChunks(asset);
        ManifestReader.Extraction existing = ManifestReader.Extract(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize).OrThrow();
        manifest = ManifestPreparation.AddExisting(manifest, existing.Store, "image/png", options);
        int reserved = ManifestPreparation.Reserve(manifest, signer, 1, options);

        ReadOnlySpan<byte> before = asset[..HeaderEnd];
        ReadOnlySpan<byte> between = existing.Store is null ? default : asset[HeaderEnd..(int)existing.Start];
        ReadOnlySpan<byte> after = existing.Store is null ? asset[HeaderEnd..] : asset[(int)(existing.Start + existing.Length)..];
        byte[] output = new byte[checked(HeaderEnd + reserved + ChunkOverhead + between.Length + after.Length)];
        before.CopyTo(output);
        Span<byte> chunk = output.AsSpan(HeaderEnd, reserved + ChunkOverhead);
        between.CopyTo(output.AsSpan(HeaderEnd + chunk.Length));
        after.CopyTo(output.AsSpan(HeaderEnd + chunk.Length + between.Length));

        var binding = new DataHashBinding(manifest, signer, HeaderEnd + 8, reserved, new DataHashBindingOptions
        {
            Exclusion = new DataHashRange(HeaderEnd, chunk.Length),
            TimeProvider = options.TimeProvider,
            TimestampClient = options.TimestampClient,
        });
        byte[] store = binding.Complete(output);
        BinaryPrimitives.WriteInt32BigEndian(chunk, reserved);
        "caBX"u8.CopyTo(chunk[4..]);
        store.CopyTo(chunk[8..]);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[(8 + reserved)..], Crc32.Compute(chunk.Slice(4, 4 + reserved)));
        return output;
    }

    // A file that ends in the middle would be signed as if it were whole.
    private static void CheckChunks(ReadOnlySpan<byte> image)
    {
        if (!image.StartsWith(Signature) || image.Length < HeaderEnd || !image.Slice(12, 4).SequenceEqual("IHDR"u8) || BinaryPrimitives.ReadUInt32BigEndian(image[8..]) != 13)
        {
            throw new FormatException("The data is not a PNG file.");
        }

        int at = HeaderEnd;
        while (image.Length - at >= ChunkOverhead)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(image[at..]);
            if (length > image.Length - at - ChunkOverhead)
            {
                break;
            }

            if (image.Slice(at + 4, 4).SequenceEqual("IEND"u8))
            {
                return;
            }

            at += ChunkOverhead + (int)length;
        }

        throw new FormatException("The PNG file is cut off: it has no IEND chunk.");
    }
}
