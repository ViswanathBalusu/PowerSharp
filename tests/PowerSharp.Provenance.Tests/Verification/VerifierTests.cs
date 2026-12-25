// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Enhancements;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Tests.Verification;

/// <summary>Tests of reading and checking manifests (T40.24.01, FR-ENH-164, FR-ENH-408).</summary>
[TestClass]
public sealed class VerifierTests
{
    private static ProvenanceVerifierOptions Trusting => new() { TrustAnchors = [SignedImages.Root.RawData] };

    [TestMethod]
    public void ASignedImage_IsValid_AndSaysWhoMadeIt()
    {
        foreach ((byte[] file, ManifestLocation location) in new[] { (SignedImages.Png(), ManifestLocation.Png), (SignedImages.Jpeg(), ManifestLocation.Jpeg) })
        {
            VerificationResult result = ProvenanceVerifier.Verify(file, Trusting);

            Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
            Assert.AreEqual(location, result.Location);
            Assert.AreEqual(SignerTrust.Trusted, result.Trust, result.TrustReason);
            Assert.AreEqual("CN=Test signer", result.Signer);
            Assert.AreEqual(ProvenanceSigningAlgorithm.ES256, result.Algorithm);
            Assert.AreEqual("Image maker/2.0", result.ClaimGenerator);
            Assert.AreEqual("chart.png", result.Title);
            Assert.IsTrue(result.IsAiGenerated);
            Assert.IsFalse(result.HasUncoveredBytes);
        }
    }

    [TestMethod]
    public void ASidecar_IsCheckedWithItsFile()
    {
        (byte[] file, byte[] sidecar) = SignedImages.WithSidecar();

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifySidecar(file, sidecar).Status);
        file[3] ^= 1;
        Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.VerifySidecar(file, sidecar).Status);
        Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.Verify(sidecar).Status);
        Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.VerifySidecar(file, file).Status);
    }

    [TestMethod]
    public void AFileWithoutAManifest_HasNone()
    {
        byte[] jpegOfOthers = [0xFF, 0xD8, 0xFF, 0xEB, 0, 6, 0x4A, 0x50, 0, 1, 0xFF, 0xD9];
        foreach (byte[] file in new[] { [], "GIF89a"u8.ToArray(), jpegOfOthers })
        {
            Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(file).Status);
        }
    }

    [TestMethod]
    public void EveryChangedByte_IsFound()
    {
        // Three ranges are covered by nothing: the CRC of the chunk, which belongs to PNG, the name of the manifest, which nothing refers to and the result does not
        // have, and the unsigned header of the signature that fills the reserved space with zeros.
        foreach (byte[] file in new[] { SignedImages.Png(), SignedImages.Jpeg() })
        {
            var missed = new List<int>();
            for (int i = 0; i < file.Length; i++)
            {
                byte[] changed = [.. file];
                changed[i] ^= 0x55;

                VerificationResult result = ProvenanceVerifier.Verify(changed);

                Assert.IsTrue(result.Status != ManifestStatus.Invalid || result.Reason is { Length: > 0 });
                if (result.Status == ManifestStatus.Valid && !IsOutsideOfTheSignature(file, i))
                {
                    missed.Add(i);
                }
            }

            Assert.AreEqual(string.Empty, string.Join(' ', missed));
        }
    }

    [TestMethod]
    public void EveryCutFile_GivesAResult()
    {
        foreach (byte[] file in new[] { SignedImages.Png(), SignedImages.Jpeg() })
        {
            for (int length = 0; length < file.Length; length += 5)
            {
                Assert.AreNotEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(file.AsMemory(0, length)).Status);
            }
        }
    }

    [TestMethod]
    public void AnotherAnchor_DoesNotTrustTheSigner_AndNoAnchorSaysNothing()
    {
        using X509Certificate2 other = SelfSigned();
        byte[] file = SignedImages.Png();

        VerificationResult untrusted = ProvenanceVerifier.Verify(file, new ProvenanceVerifierOptions { TrustAnchors = [other.RawData] });

        Assert.AreEqual(ManifestStatus.Valid, untrusted.Status);
        Assert.AreEqual(SignerTrust.Untrusted, untrusted.Trust);
        Assert.IsNotNull(untrusted.TrustReason);
        Assert.AreEqual(SignerTrust.NotChecked, ProvenanceVerifier.Verify(file).Trust);
        VerificationResult late = ProvenanceVerifier.Verify(file, Trusting with { TimeProvider = new Later() });
        Assert.AreEqual(SignerTrust.Untrusted, late.Trust);
        Assert.Contains("time", late.TrustReason!);
    }

    [TestMethod]
    public void AManifestAboveTheLimit_IsNotRead()
    {
        var options = new ProvenanceVerifierOptions { Limits = new EnhancementLimits { MaxManifestBytes = 1024 } };
        foreach (byte[] file in new[] { SignedImages.Png(), SignedImages.Jpeg() })
        {
            VerificationResult result = ProvenanceVerifier.Verify(file, options);

            Assert.AreEqual(ManifestStatus.Invalid, result.Status);
            Assert.Contains("1024", result.Reason!);
        }
    }

    [TestMethod]
    public void BytesThatTheSignerLeftOut_AreSaid()
    {
        // The signer also leaves out the image data behind the manifest.
        byte[] whole = SignedImages.Png();
        const int Start = 33;
        byte[] file = SignedImages.Png(exclusion: new DataHashRange(Start, whole.Length - Start));

        VerificationResult result = ProvenanceVerifier.Verify(file);

        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.IsTrue(result.HasUncoveredBytes);
    }

    [TestMethod]
    public void ASignatureOfAnotherKey_IsInvalid()
    {
        using X509Certificate2 other = SelfSigned();
        var signer = new Impostor(new X509ProvenanceSigner(other), SignedImages.Signer().CertificateChain);

        VerificationResult result = ProvenanceVerifier.Verify(SignedImages.Png(signer: signer), Trusting);

        Assert.AreEqual(ManifestStatus.Invalid, result.Status);
        Assert.AreEqual("The signature does not fit the claim.", result.Reason);
        Assert.IsNull(result.Signer, "Nobody signed it, so no name is given.");
    }

    [TestMethod]
    public void AWrongAnchor_IsAnErrorOfTheCaller()
    {
        _ = Assert.Throws<ArgumentException>(() => ProvenanceVerifier.Verify(new byte[1], new ProvenanceVerifierOptions { TrustAnchors = [new byte[] { 1, 2 }] }));
    }

    // The CRC of the PNG chunk is in the excluded range and not in the store. In a JPEG file it is the number of the box, which only has to be the same in all segments.
    private static bool IsOutsideOfTheSignature(byte[] file, int index)
    {
        if (file[0] == 0x89 && index >= 33 + 8 + SignedImages.Reserved && index < 33 + 12 + SignedImages.Reserved)
        {
            return true;
        }

        int name = file.AsSpan().IndexOf("urn:c2pa:"u8);
        Assert.IsGreaterThan(0, name);
        if (index >= name && index < name + "urn:c2pa:".Length + 36)
        {
            return true;
        }

        // The last "pad" of the file: its name and the byte string with two bytes for its length. The null of the payload and the 64 bytes of the signature follow.
        int pad = file.AsSpan().LastIndexOf("cpad"u8);
        Assert.IsGreaterThan(0, pad);
        Assert.AreEqual(0x59, file[pad + 4]);
        int storeEnd = file[0] == 0x89 ? 33 + 8 + SignedImages.Reserved : file.Length - SignedImages.JpegEndLength;
        return index >= pad && index < storeEnd - 67;
    }

    private static X509Certificate2 SelfSigned()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest("CN=Somebody else", key, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    private sealed class Later : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return DateTimeOffset.UtcNow.AddYears(1);
        }
    }

    // Signs with its own key and shows the certificate of somebody else.
    private sealed class Impostor(X509ProvenanceSigner key, IReadOnlyList<ReadOnlyMemory<byte>> chain) : IProvenanceSigner
    {
        public ProvenanceSigningAlgorithm Algorithm => key.Algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain => chain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            return key.Sign(data);
        }
    }
}
