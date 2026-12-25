// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Enhancements;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Embedding;

/// <summary>Tests of manifests in JPEG and PNG files (T40.23.01, FR-ENH-161).</summary>
[TestClass]
[Requirement("FR-ENH-161")]
public sealed class RasterEmbeddingTests
{
    private static readonly ProvenanceVerifierOptions s_trusting = new() { TrustAnchors = [SignedImages.Root.RawData] };

    private delegate byte[] Embedder(ReadOnlySpan<byte> asset, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options);

    private static (byte[] File, Embedder Embed, ManifestLocation Location)[] Formats =>
        [(TestImages.Png, PngEmbedder.Embed, ManifestLocation.Png), (TestImages.Jpeg, JpegEmbedder.Embed, ManifestLocation.Jpeg)];

    [TestMethod]
    public void TheFile_IsValid_AndItsPixelsAreTheSame()
    {
        foreach ((byte[] file, Embedder embed, ManifestLocation location) in Formats)
        {
            byte[] original = [.. file];

            byte[] signed = embed(file, SignedImages.Manifest, SignedImages.Signer(), null);

            VerificationResult result = ProvenanceVerifier.Verify(signed, s_trusting);
            Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
            Assert.AreEqual(location, result.Location);
            Assert.AreEqual(SignerTrust.Trusted, result.Trust, result.TrustReason);
            Assert.IsFalse(result.HasUncoveredBytes);
            Assert.AreEqual("chart.png", result.Title);
            Assert.IsTrue(result.IsAiGenerated);
            CollectionAssert.AreEqual(original, file, "The input does not change.");
            CollectionAssert.AreEqual(TestImages.Pixels(file), TestImages.Pixels(signed));
        }
    }

    [TestMethod]
    public void TheExclusion_IsExactlyTheEmbeddedBytes()
    {
        foreach ((byte[] file, Embedder embed, _) in Formats)
        {
            byte[] signed = embed(file, SignedImages.Manifest, SignedImages.Signer(), null);

            DataHashRange range = Assert.ContainsSingle(Binding(signed).Exclusions);
            Assert.AreEqual(signed.Length - file.Length, range.Length);
            CollectionAssert.AreEqual(file, Without(signed, range), "Without the excluded bytes it is the file as it was.");
        }
    }

    [TestMethod]
    public void EveryChangedByte_IsFound()
    {
        foreach ((byte[] file, Embedder embed, ManifestLocation location) in Formats)
        {
            byte[] signed = embed(file, SignedImages.Manifest, SignedImages.Signer(), null);
            DataHashRange range = Binding(signed).Exclusions[0];
            int name = signed.AsSpan().IndexOf("urn:c2pa:"u8);
            int pad = signed.AsSpan().LastIndexOf("cpad"u8) + 1;
            var missed = new List<int>();
            for (int i = 0; i < signed.Length; i++)
            {
                byte[] changed = [.. signed];
                changed[i] ^= 0x55;

                // Nothing signs the name of the active manifest, which nothing refers to, the name of the header with the padding of the signature, nor the number of a JUMBF box that lies in
                // one segment. None of them changes what the manifest says.
                bool isName = (i >= name && i < name + "urn:c2pa:".Length + 36) || (i >= pad && i < pad + 3);
                bool isBoxNumber = location == ManifestLocation.Jpeg && i >= range.Start + 6 && i < range.Start + 8;
                if (ProvenanceVerifier.Verify(changed).Status == ManifestStatus.Valid && !isName && !isBoxNumber)
                {
                    missed.Add(i);
                }
            }

            Assert.AreEqual(string.Empty, string.Join(' ', missed), location.ToString());
        }
    }

    [TestMethod]
    public void TheChunk_LiesBeforeTheImageData()
    {
        byte[] signed = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer());

        List<string> chunks = [];
        for (int at = 8; at < signed.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(signed.AsSpan(at));
            chunks.Add(Encoding.ASCII.GetString(signed, at + 4, 4));
            Assert.AreEqual(Crc32.Compute(signed.AsSpan(at + 4, length + 4)), BinaryPrimitives.ReadUInt32BigEndian(signed.AsSpan(at + 8 + length)), chunks[^1]);
            at += length + 12;
        }

        Assert.AreEqual("IHDR", chunks[0]);
        Assert.AreEqual("caBX", chunks[1]);
        Assert.IsGreaterThan(1, chunks.IndexOf("IDAT"));
        Assert.HasCount(1, chunks.Where(static chunk => chunk == "caBX"));
    }

    [TestMethod]
    public void TheSegments_FollowTheHeaders_AndALargeStoreGoesOnInTheNextOnes()
    {
        byte[] exif = [0xFF, 0xE1, 0, 8, .. "Exif\0\0"u8];
        int app0 = 4 + BinaryPrimitives.ReadUInt16BigEndian(TestImages.Jpeg.AsSpan(4));
        byte[] file = [.. TestImages.Jpeg[..app0], .. exif, .. TestImages.Jpeg[app0..]];
        Assert.AreEqual(0xE0, file[3]);
        var large = new ProvenanceManifest(
            SignedImages.Manifest.ContentHash.Span,
            [.. SignedImages.Manifest.Assertions, new CborAssertion("org.example.large", CborValue.FromByteString(RandomNumberGenerator.GetBytes(150_000)))]);

        byte[] signed = JpegEmbedder.Embed(file, large, SignedImages.Signer());

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(signed).Status);
        CollectionAssert.AreEqual(TestImages.Pixels(TestImages.Jpeg), TestImages.Pixels(signed));
        int start = app0 + exif.Length;
        byte[] boxHeader = signed[(start + 12)..(start + 20)];
        int stored = 8;
        int at = start;
        for (uint sequence = 1; signed[at + 1] == 0xEB; sequence++)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(signed.AsSpan(at + 2));
            Assert.IsTrue(signed.AsSpan(at + 4, 2).SequenceEqual("JP"u8));
            Assert.AreEqual(1, BinaryPrimitives.ReadUInt16BigEndian(signed.AsSpan(at + 6)));
            Assert.AreEqual(sequence, BinaryPrimitives.ReadUInt32BigEndian(signed.AsSpan(at + 8)));
            CollectionAssert.AreEqual(boxHeader, signed[(at + 12)..(at + 20)], "Every segment repeats the header of the box.");
            stored += length - 18;
            at += length + 2;
        }

        Assert.AreEqual(3 * 20, at - start - (stored - 8), "Three segments.");
        Assert.AreEqual(BinaryPrimitives.ReadInt32BigEndian(boxHeader), stored);
    }

    [TestMethod]
    public void AnotherJumbfBox_Stays_AndKeepsItsNumber()
    {
        byte[] other = [0xFF, 0xEB, 0, 34, .. "JP"u8, 0, 1, 0, 0, 0, 1, 0, 0, 0, 24, .. "jumb"u8, 0, 0, 0, 16, .. "jumx"u8, 1, 2, 3, 4, 5, 6, 7, 8];
        byte[] file = [.. TestImages.Jpeg[..2], .. other, .. TestImages.Jpeg[2..]];

        byte[] signed = JpegEmbedder.Embed(file, SignedImages.Manifest, SignedImages.Signer());

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(signed).Status);
        DataHashRange range = Binding(signed).Exclusions[0];
        CollectionAssert.AreEqual(file, Without(signed, range));
        Assert.AreEqual(2, BinaryPrimitives.ReadUInt16BigEndian(signed.AsSpan((int)range.Start + 6)));
    }

    [TestMethod]
    public void AnExistingManifest_BecomesAnIngredient()
    {
        foreach ((byte[] file, Embedder embed, _) in Formats)
        {
            byte[] once = embed(file, SignedImages.Manifest, SignedImages.Signer(), null);

            byte[] twice = embed(once, SignedImages.Manifest, SignedImages.Signer(), null);
            byte[] thrice = embed(twice, SignedImages.Manifest, SignedImages.Signer(), null);

            Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(twice).Status);
            VerificationResult result = ProvenanceVerifier.Verify(thrice);
            Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
            Assert.IsTrue(result.IsAiGenerated, "The source type of the action stays.");
            CollectionAssert.AreEqual(file, Without(thrice, Binding(thrice).Exclusions[0]), "The old manifest is not left beside the new one.");
            CollectionAssert.AreEqual(TestImages.Pixels(file), TestImages.Pixels(thrice));

            byte[] store = Store(thrice);
            IReadOnlyList<JumbfBox> manifests = JumbfReader.ReadSingle(store).Children;
            Assert.HasCount(3, manifests);
            Assert.HasCount(3, manifests.Select(static manifest => manifest.Label).Distinct());
            foreach (byte[] earlier in new[] { once, twice })
            {
                byte[] manifest = Active(Store(earlier));
                Assert.IsGreaterThan(0, store.AsSpan().IndexOf(manifest), "The old manifest is there byte for byte.");
            }

            Assert.AreEqual("c2pa.opened,c2pa.edited", TestImages.Actions(store));
            CborValue ingredient = TestImages.Assertion(store, IngredientAssertion.AssertionLabel);
            Assert.AreEqual("parentOf", TestImages.Text(ingredient, "relationship"));
            Assert.IsTrue(ingredient.TryGetValue("activeManifest", out CborValue? reference));
            Assert.AreEqual("self#jumbf=/c2pa/" + manifests[1].Label, TestImages.Text(reference, "url"));
            Assert.IsTrue(reference.TryGetValue("hash", out CborValue? hash));
            CollectionAssert.AreEqual(SHA256.HashData(Active(Store(twice)).AsSpan(8)), hash.ByteStringValue.ToArray());
        }
    }

    [TestMethod]
    public void AnExistingManifest_OfAnAssetWithAParent_IsAComponent()
    {
        byte[] once = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer());
        var parent = new IngredientAssertion(IngredientRelationship.ParentOf, "photo.jpg") { Manifest = SignedImages.Manifest };
        var manifest = new ProvenanceManifest(SHA256.HashData([1]), [new ActionsAssertion([ManifestAction.Opened(parent)]), parent]);

        byte[] store = Store(PngEmbedder.Embed(once, manifest, SignedImages.Signer()));

        Assert.AreEqual("c2pa.opened,c2pa.placed", TestImages.Actions(store));
        Assert.AreEqual("componentOf", TestImages.Text(TestImages.Assertion(store, IngredientAssertion.AssertionLabel + "__1"), "relationship"));
    }

    [TestMethod]
    public void ADamagedManifest_IsNotDropped()
    {
        foreach ((byte[] file, Embedder embed, _) in Formats)
        {
            byte[] signed = embed(file, SignedImages.Manifest, SignedImages.Signer(), null);
            int box = signed.AsSpan().IndexOf("jumd"u8);

            // The length of the description box, so that the boxes cannot be read.
            signed[box - 1] ^= 1;

            FormatException error = Assert.Throws<FormatException>(() => embed(signed, SignedImages.Manifest, SignedImages.Signer(), null));

            Assert.Contains("ingredient", error.Message);
        }
    }

    [TestMethod]
    public void ACutOrForeignFile_IsRefused()
    {
        foreach ((byte[] file, Embedder embed, ManifestLocation location) in Formats)
        {
            _ = Assert.Throws<FormatException>(() => embed([], SignedImages.Manifest, SignedImages.Signer(), null));
            _ = Assert.Throws<FormatException>(() => embed("GIF89a"u8, SignedImages.Manifest, SignedImages.Signer(), null));
            _ = Assert.Throws<FormatException>(() => embed(location == ManifestLocation.Png ? TestImages.Jpeg : TestImages.Png, SignedImages.Manifest, SignedImages.Signer(), null));
            int end = location == ManifestLocation.Png ? file.Length - 12 : file.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, 0xDA]);
            foreach (int length in new[] { 3, 8, 20, end / 2, end })
            {
                _ = Assert.Throws<FormatException>(() => embed(file.AsSpan(0, length), SignedImages.Manifest, SignedImages.Signer(), null), length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    public void TheReserve_FitsRsaKeysAndTimestamps()
    {
        using var key = RSA.Create(4096);
        using X509Certificate2 certificate = new CertificateRequest("CN=Test RSA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var clock = new Timestamps();
        var options = new ProvenanceEmbeddingOptions { TimestampClient = clock };

        byte[] signed = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, new X509ProvenanceSigner(certificate, algorithm: ProvenanceSigningAlgorithm.PS384), options);

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(signed).Status);
        Assert.AreEqual(1, clock.Requests, "A signature is stamped once.");
        Assert.IsGreaterThan(0, signed.AsSpan().IndexOf("sigTst2"u8));
        _ = Assert.Throws<InvalidOperationException>(() => PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer(), new ProvenanceEmbeddingOptions { ReservedSize = 200 }));
        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer(), new ProvenanceEmbeddingOptions { ReservedSize = 9000 })).Status);
    }

    [TestMethod]
    public void TheLimits_AreThoseOfTheOptions()
    {
        byte[] signed = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer());
        var limits = new ProvenanceEmbeddingOptions { Limits = new EnhancementLimits { MaxManifestBytes = 1024 } };

        _ = Assert.Throws<InvalidOperationException>(() => PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer(), limits));
        _ = Assert.Throws<FormatException>(() => PngEmbedder.Embed(signed, SignedImages.Manifest, SignedImages.Signer(), limits));
    }

    [TestMethod]
    public void TheClaim_IsTheSameInEveryRun()
    {
        var options = new ProvenanceEmbeddingOptions { TimeProvider = new FixedTime() };
        var signer = new RecordingSigner(SignedImages.Signer());

        _ = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, signer, options);
        _ = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, signer, options);

        CollectionAssert.AreEqual(signer.Signed[0], signer.Signed[^1]);
    }

    internal static DataHashAssertion Binding(byte[] file)
    {
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(Store(file), out DataHashAssertion? assertion));
        return assertion;
    }

    internal static byte[] Store(byte[] file)
    {
        Assert.IsTrue(ManifestReader.TryRead(file, null, out byte[]? store, out _, out string? error), error);
        return store;
    }

    internal static byte[] Active(byte[] store)
    {
        return JumbfWriter.Write(JumbfReader.ReadSingle(store).Children[^1]);
    }

    private static byte[] Without(byte[] file, DataHashRange range)
    {
        return [.. file[..(int)range.Start], .. file[(int)range.End..]];
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);
        }
    }

    private sealed class Timestamps : ITimestampClient
    {
        public int Requests { get; private set; }

        public byte[] GetTimestampToken(TimestampRequest request)
        {
            Requests++;
            return [0x30, 0x82, 0x17, 0x70, .. new byte[6000]];
        }
    }

    private sealed class RecordingSigner(IProvenanceSigner inner) : IProvenanceSigner
    {
        public List<byte[]> Signed { get; } = [];

        public ProvenanceSigningAlgorithm Algorithm => inner.Algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain => inner.CertificateChain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            Signed.Add(data.ToArray());
            return inner.Sign(data);
        }
    }
}
