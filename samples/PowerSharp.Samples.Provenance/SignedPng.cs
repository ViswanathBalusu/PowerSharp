// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Samples.Provenance;

/// <summary>Puts a signed manifest into a PNG file: C2PA has a chunk of its own for it, <c>caBX</c>, which this class writes behind the header chunk.</summary>
internal static class SignedPng
{
    // The signature of the format and the header chunk, which is always first and has 13 bytes of data.
    private const int HeaderEnd = 8 + 25;
    private const int ChunkOverhead = 12;

    /// <summary>Signs a picture.</summary>
    /// <param name="png">The picture.</param>
    /// <param name="manifest">What is said about it.</param>
    /// <param name="signer">Signs with the certificate of the caller.</param>
    /// <param name="reserved">The space for the manifest. A long chain of certificates or a time stamp needs more.</param>
    internal static byte[] Sign(byte[] png, ProvenanceManifest manifest, IProvenanceSigner signer, int reserved = 16 * 1024)
    {
        // The hash covers the whole file but this chunk.
        var options = new DataHashBindingOptions { Exclusion = new DataHashRange(HeaderEnd, reserved + ChunkOverhead) };
        var binding = new DataHashBinding(manifest, signer, HeaderEnd + 8, reserved, options);
        byte[] file = [.. png[..HeaderEnd], .. Chunk(binding.CreatePlaceholder()), .. png[HeaderEnd..]];

        // The file has its final size now, so its hash can be computed and signed.
        return [.. png[..HeaderEnd], .. Chunk(binding.Complete(file)), .. png[HeaderEnd..]];
    }

    private static byte[] Chunk(byte[] data)
    {
        byte[] chunk = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes("caBX"), .. data, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(chunk.Length - 4), Crc(chunk.AsSpan(4, data.Length + 4)));
        return chunk;
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
            }
        }

        return ~crc;
    }
}
