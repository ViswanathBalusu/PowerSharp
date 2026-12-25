// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Tests.Verification;

/// <summary>Small images with a manifest, signed with keys that are made for the test run.</summary>
internal static class SignedImages
{
    public const int Reserved = 4096;

    private static readonly Lazy<X509Certificate2> s_root = new(CreateRoot);
    private static readonly Lazy<X509Certificate2> s_leaf = new(CreateLeaf);

    public static X509Certificate2 Root => s_root.Value;

    public static X509Certificate2 Leaf => s_leaf.Value;

    public static ProvenanceManifest Manifest { get; } = new(
        SHA256.HashData([7]),
        [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.TrainedAlgorithmicMedia, new DateTimeOffset(2026, 12, 11, 9, 30, 15, TimeSpan.Zero))])],
        "chart.png",
        new ClaimGeneratorInfo("Image maker", "2.0"));

    public static byte[] Png(ProvenanceManifest? manifest = null, IProvenanceSigner? signer = null, DataHashRange? exclusion = null)
    {
        byte[] start = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0])];
        byte[] end = [.. Chunk("IDAT", [0x78, 0x01, 0x01, 2, 0, 0xFD, 0xFF, 0, 0x80, 0, 0x82, 0, 0x81]), .. Chunk("IEND", [])];
        DataHashBinding binding = Bind(manifest, signer, start.Length + 8, exclusion ?? new DataHashRange(start.Length, Reserved + 12));
        byte[] store = binding.Complete([.. start, .. Chunk("caBX", binding.CreatePlaceholder()), .. end]);
        return [.. start, .. Chunk("caBX", store), .. end];
    }

    /// <summary>A PNG file without a manifest, of another width for every number.</summary>
    public static byte[] Unsigned(byte width)
    {
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", [0, 0, 0, width, 0, 0, 0, 1, 8, 0, 0, 0, 0]), .. Chunk("IEND", [])];
    }

    /// <summary>A JPEG file whose manifest lies in two segments.</summary>
    public static byte[] Jpeg()
    {
        byte[] start = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0];
        byte[] end = [0xFF, 0xC0, 0, 11, 8, 0, 1, 0, 1, 1, 1, 0x11, 0, 0xFF, 0xDA, 0, 8, 1, 1, 0, 0, 63, 0, 0x12, 0x34, 0xFF, 0xD9];
        int length = Segments(new byte[Reserved]).Length;
        DataHashBinding binding = Bind(null, null, start.Length + 12, new DataHashRange(start.Length, length));
        byte[] store = binding.Complete([.. start, .. new byte[length], .. end]);
        return [.. start, .. Segments(store), .. end];
    }

    public static (byte[] File, byte[] Sidecar) WithSidecar()
    {
        byte[] file = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("any format ", 20)));

        // The binding writes into the file itself. A sidecar leaves nothing of its file out.
        var hash = CborValue.CreateTextMap(
        [
            new("name", CborValue.FromText("jumbf manifest")),
            new("alg", CborValue.FromText("sha256")),
            new("hash", CborValue.FromByteString(SHA256.HashData(file))),
            new("pad", CborValue.FromByteString(ReadOnlyMemory<byte>.Empty)),
        ]);
        var manifest = new ProvenanceManifest(Manifest.ContentHash.Span, [.. Manifest.Assertions, new CborAssertion(DataHashBinding.AssertionLabel, hash)], Manifest.Title, Manifest.ClaimGenerator);
        return (file, new ManifestStoreWriter(TimeProvider.System, CoseSign1.CreateClaimSigner(Signer())).Write(manifest));
    }

    public static byte[] Chunk(string type, byte[] data)
    {
        byte[] chunk = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(type), .. data, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(data.Length + 8), Crc32.Compute(chunk.AsSpan(4, data.Length + 4)));
        return chunk;
    }

    private static byte[] Segments(byte[] store)
    {
        const int First = 3000;
        return [.. Segment(1, store[..8], store[8..First]), .. Segment(2, store[..8], store[First..])];

        static byte[] Segment(byte sequence, byte[] header, byte[] part)
        {
            int length = 2 + 8 + header.Length + part.Length;
            return [0xFF, 0xEB, (byte)(length >> 8), (byte)length, 0x4A, 0x50, 0, 1, 0, 0, 0, sequence, .. header, .. part];
        }
    }

    private static DataHashBinding Bind(ProvenanceManifest? manifest, IProvenanceSigner? signer, long offset, DataHashRange exclusion)
    {
        return new DataHashBinding(manifest ?? Manifest, signer ?? Signer(), offset, Reserved, new DataHashBindingOptions { Exclusion = exclusion, TimeProvider = TimeProvider.System });
    }

    public static X509ProvenanceSigner Signer()
    {
        return new X509ProvenanceSigner(Leaf);
    }

    private static X509Certificate2 CreateRoot()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Test root", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(60));
    }

    private static X509Certificate2 CreateLeaf()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Test signer", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        using X509Certificate2 signed = request.Create(Root, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), [1, 2, 3, 4]);
        return signed.CopyWithPrivateKey(key);
    }
}
