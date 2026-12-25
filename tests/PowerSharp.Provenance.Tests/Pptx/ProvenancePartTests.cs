// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Pptx;

/// <summary>Tests of the manifest part of a package (T40.23.04, FR-ENH-162, SR-ENH-001, SR-ENH-004).</summary>
[TestClass]
[Requirement("FR-ENH-162")]
[Requirement("SR-ENH-001")]
public sealed class ProvenancePartTests
{
    private const string Item = "powersharp/provenance/manifest.c2pa";

    private static readonly ProvenanceVerifierOptions s_trusting = new() { TrustAnchors = [SignedImages.Root.RawData] };

    [TestMethod]
    public void ASignedPackage_HasThePart_AndIsValid()
    {
        byte[] plain = Deck("Quarter");
        byte[] signed = Embed(plain);

        VerificationResult result = ProvenanceVerifier.Verify(signed, s_trusting);

        Assert.AreEqual(ManifestStatus.Valid, result.Status, result.Reason);
        Assert.AreEqual(ManifestLocation.Pptx, result.Location);
        Assert.AreEqual(SignerTrust.Trusted, result.Trust);
        Assert.IsFalse(result.HasUncoveredBytes);
        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(plain).Status);
        using (var stream = new MemoryStream(signed))
        {
            Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.VerifyStream(stream, s_trusting).Status, "The stream gives the same.");
            Assert.IsTrue(ProvenancePart.TryRead(stream, null, out byte[]? store, out string? error), error);
            CollectionAssert.AreEqual(Read(signed)[Item], store);
        }

        Dictionary<string, byte[]> before = Read(plain);
        Dictionary<string, byte[]> after = Read(signed);
        Assert.HasCount(before.Count + 1, after);
        foreach ((string name, byte[] content) in before.Where(static entry => entry.Key is not ("[Content_Types].xml" or "_rels/.rels")))
        {
            CollectionAssert.AreEqual(content, after[name], name);
        }

        Assert.Contains("<Override PartName=\"/" + Item + "\" ContentType=\"application/vnd.powersharp.c2pa+cbor\"", Encoding.UTF8.GetString(after["[Content_Types].xml"]));
        string relationships = Encoding.UTF8.GetString(after["_rels/.rels"]);
        Assert.Contains("Type=\"http://schemas.powersharp.dev/2026/relationships/provenance\"", relationships);
        Assert.Contains("Target=\"" + Item + "\"", relationships.Replace("Target=\"/", "Target=\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheHash_LeavesOutTheStoreAndItsChecksums_AndNothingElse()
    {
        byte[] signed = Embed(Deck("Hash"));
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(Read(signed)[Item], out DataHashAssertion? assertion));

        Assert.HasCount(3, assertion.Exclusions);
        Assert.HasCount(2, assertion.Exclusions.Where(static range => range.Length == 4).ToArray());
        for (int i = 0; i < signed.Length; i += i < 4096 || i > signed.Length - 4096 ? 1 : 61)
        {
            if (assertion.Exclusions.Any(range => i >= range.Start && i < range.End && range.Length > 4))
            {
                continue;
            }

            // The end record and the headers are part of it, and so are the two checksums, which have to be those of the store.
            byte[] changed = [.. signed];
            changed[i] ^= 0x20;
            Assert.AreNotEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(changed).Status, "Byte " + i);
        }
    }

    [TestMethod]
    public void EveryChangedByteOfTheStore_IsFound()
    {
        byte[] signed = Embed(Deck("Store"));
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(Read(signed)[Item], out DataHashAssertion? assertion));
        DataHashRange store = assertion.Exclusions.Single(static range => range.Length > 4);
        for (long i = store.Start; i < store.End; i += 7)
        {
            byte[] changed = [.. signed];
            changed[i] ^= 0x55;
            Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.Verify(changed).Status, "The checksum of the archive finds byte " + i);
        }
    }

    [TestMethod]
    public void ALoad_KeepsThePart_AndASaveWritesIt()
    {
        byte[] signed = Embed(Deck("Round trip"));
        using var deck = Presentation.Load(new MemoryStream(signed));
        using var saved = new MemoryStream();

        deck.Save(saved, DocumentFormat.Pptx);

        Dictionary<string, byte[]> after = Read(saved.ToArray());
        CollectionAssert.AreEqual(Read(signed)[Item], after[Item], "The store is kept byte for byte.");
        Assert.Contains("application/vnd.powersharp.c2pa+cbor", Encoding.UTF8.GetString(after["[Content_Types].xml"]));
        Assert.Contains("relationships/provenance", Encoding.UTF8.GetString(after["_rels/.rels"]));
        Assert.AreEqual("Round trip", deck.Slides[0].GetTitle());
    }

    [TestMethod]
    [Requirement("SR-ENH-004")]
    public void ADeckWithoutThePart_OpensNormally()
    {
        byte[] signed = Embed(Deck("Without"));
        using var without = new MemoryStream();
        without.Write(signed);
        using (var archive = new ZipArchive(without, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(Item)!.Delete();
        }

        without.Position = 0;
        using var deck = Presentation.Load(without);

        Assert.AreEqual("Without", deck.Slides[0].GetTitle());
        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(without.ToArray()).Status);
    }

    [TestMethod]
    public void AnotherManifest_KeepsTheOldOneAsIngredient()
    {
        byte[] once = Embed(Deck("Twice"));
        byte[] twice = Embed(once);

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(twice, s_trusting).Status);
        byte[] first = Read(once)[Item];
        byte[] second = Read(twice)[Item];
        Assert.HasCount(1, ManifestStoreWriter.ReadManifests(first, JumbfReaderOptions.Default));
        Assert.HasCount(2, ManifestStoreWriter.ReadManifests(second, JumbfReaderOptions.Default));
        Assert.HasCount(Read(once).Count, Read(twice));
    }

    [TestMethod]
    public void WhatIsNoPackage_IsRefused_AndNothingIsWritten()
    {
        using var output = new MemoryStream();
        foreach (byte[] data in (byte[][])[[], [1, 2, 3], "PK\u0003\u0004 and then nothing of an archive"u8.ToArray(), SignedImages.Png()])
        {
            using var stream = new MemoryStream(data);
            Exception exception = Assert.Throws<Exception>(() => ProvenancePart.Embed(stream, output, SignedImages.Manifest, SignedImages.Signer()));
            Assert.IsTrue(exception is FormatException or PowerSharpException, exception.GetType().Name);
        }

        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void AStoreThatCannotBeRead_IsNotDropped()
    {
        using var broken = new MemoryStream();
        broken.Write(Embed(Deck("Broken")));
        using (var archive = new ZipArchive(broken, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(Item)!.Delete();
            using Stream entry = archive.CreateEntry(Item).Open();
            entry.Write("no boxes"u8);
        }

        using var output = new MemoryStream();
        _ = Assert.ThrowsExactly<FormatException>(() => ProvenancePart.Embed(broken, output, SignedImages.Manifest, SignedImages.Signer()));
        Assert.AreEqual(ManifestStatus.Invalid, ProvenanceVerifier.Verify(broken.ToArray()).Status);
    }

    [TestMethod]
    public void ACompressedStore_IsRead()
    {
        byte[] signed = Embed(Deck("Compressed"));
        using var packed = new MemoryStream();
        packed.Write(signed);
        using (var archive = new ZipArchive(packed, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(Item)!.Delete();
            using Stream entry = archive.CreateEntry(Item, CompressionLevel.SmallestSize).Open();
            entry.Write(Read(signed)[Item]);
        }

        // Another program wrote the archive again, so the bytes are not those that were signed.
        Assert.IsTrue(ProvenancePart.TryRead(packed, null, out byte[]? store, out string? error), error);
        CollectionAssert.AreEqual(Read(signed)[Item], store);
        VerificationResult result = ProvenanceVerifier.Verify(packed.ToArray());
        Assert.AreEqual(ManifestStatus.Invalid, result.Status);
        Assert.AreEqual(ManifestLocation.Pptx, result.Location);
    }

    internal static byte[] Deck(string title)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + ElementRef.Of(deck.Slides[0].Shapes.Shapes[0]) + "\",\"text\":\"" + title + "\"}]}");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, result.ToJson(OperationRegistry.Core));
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    internal static Dictionary<string, byte[]> Read(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        return archive.Entries.ToDictionary(static entry => entry.FullName, static entry =>
        {
            using Stream stream = entry.Open();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            return content.ToArray();
        });
    }

    private static byte[] Embed(byte[] package)
    {
        using var input = new MemoryStream(package, writable: false);
        using var output = new MemoryStream();
        ProvenancePart.Embed(input, output, SignedImages.Manifest, SignedImages.Signer());
        return output.ToArray();
    }
}
