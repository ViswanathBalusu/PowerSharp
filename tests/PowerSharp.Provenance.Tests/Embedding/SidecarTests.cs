// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Embedding;

/// <summary>Tests of manifests beside a file (T40.23.03, FR-ENH-161).</summary>
[TestClass]
[Requirement("FR-ENH-161")]
public sealed class SidecarTests
{
    private static readonly byte[] s_file = Encoding.UTF8.GetBytes("""<svg xmlns="http://www.w3.org/2000/svg" width="4" height="3"/>""");

    [TestMethod]
    public void TheHash_CoversTheWholeFile()
    {
        byte[] sidecar = SidecarWriter.Write(s_file, SignedImages.Manifest, SignedImages.Signer());

        VerificationResult result = ProvenanceVerifier.VerifySidecar(s_file, sidecar, new ProvenanceVerifierOptions { TrustAnchors = [SignedImages.Root.RawData] });
        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.AreEqual(ManifestLocation.Sidecar, result.Location);
        Assert.AreEqual(SignerTrust.Trusted, result.Trust);
        Assert.IsFalse(result.HasUncoveredBytes);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(sidecar, out DataHashAssertion? assertion));
        Assert.IsEmpty(assertion.Exclusions);
        for (int i = 0; i < s_file.Length; i++)
        {
            byte[] changed = [.. s_file];
            changed[i] ^= 1;
            Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.VerifySidecar(changed, sidecar).Status, "Byte " + i);
        }

        Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.VerifySidecar((byte[])[.. s_file, 10], sidecar).Status);
    }

    [TestMethod]
    public void EveryChangedByteOfTheSidecar_IsFound()
    {
        byte[] sidecar = SidecarWriter.Write(s_file, SignedImages.Manifest, SignedImages.Signer());
        int name = sidecar.AsSpan().IndexOf("urn:c2pa:"u8);
        for (int i = 0; i < sidecar.Length; i++)
        {
            byte[] changed = [.. sidecar];
            changed[i] ^= 0x55;
            if (i < name || i >= name + 45)
            {
                Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.VerifySidecar(s_file, changed).Status, "Byte " + i);
            }
        }
    }

    [TestMethod]
    public void TheNewSidecar_KeepsTheOldOne()
    {
        byte[] first = SidecarWriter.Write(s_file, SignedImages.Manifest, SignedImages.Signer());
        byte[] edited = [.. s_file, 10];

        byte[] second = SidecarWriter.Write(edited, SignedImages.Manifest, SignedImages.Signer(), new ProvenanceEmbeddingOptions { ParentManifest = first });

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifySidecar(edited, second).Status);
        Assert.HasCount(2, JumbfReader.ReadSingle(second).Children);
        Assert.AreEqual("c2pa.opened,c2pa.edited", TestImages.Actions(second));
        _ = Assert.Throws<FormatException>(() => SidecarWriter.Write(edited, SignedImages.Manifest, SignedImages.Signer(), new ProvenanceEmbeddingOptions { ParentManifest = s_file }));
    }

    [TestMethod]
    public void TheManifestInsideTheFile_IsAnIngredient()
    {
        byte[] file = PngEmbedder.Embed(TestImages.Png, SignedImages.Manifest, SignedImages.Signer());

        byte[] sidecar = SidecarWriter.Write(file, SignedImages.Manifest, SignedImages.Signer());

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifySidecar(file, sidecar).Status);
        Assert.HasCount(2, JumbfReader.ReadSingle(sidecar).Children);
        _ = Assert.Throws<FormatException>(() => SidecarWriter.Write(sidecar, SignedImages.Manifest, SignedImages.Signer()));
    }

    [TestMethod]
    public void TheName_HasTheExtension()
    {
        Assert.AreEqual("deck.c2pa", SidecarWriter.GetFileName("deck.svg"));
        Assert.AreEqual(Path.Combine("out", "deck.v2.c2pa"), SidecarWriter.GetFileName(Path.Combine("out", "deck.v2.html")));
        _ = Assert.Throws<ArgumentException>(() => SidecarWriter.GetFileName("deck.C2PA"));
        _ = Assert.Throws<ArgumentException>(() => SidecarWriter.GetFileName(string.Empty));
    }
}
