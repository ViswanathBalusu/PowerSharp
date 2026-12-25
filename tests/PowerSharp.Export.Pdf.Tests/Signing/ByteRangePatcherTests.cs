// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Signing;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>T27.21.01: the signature field and its dictionary, and the values that are filled in when the file is complete.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ByteRangePatcherTests
{
    [TestMethod]
    [Requirement("FR-PDF-461")]
    [Requirement("FR-PDF-462")]
    [DataRow(false)]
    [DataRow(true)]
    public void SignedFile_HasAnInvisibleFieldOnTheFirstPage(bool objectStreams)
    {
        PdfExportOptions options = TestDeck.Plain with { Compression = TestDeck.Plain.Compression with { ObjectStreams = objectStreams } };
        byte[] file = SigningKit.Sign(SigningParts.Options() with { Reason = "Approved", Location = "Here", ContactInfo = "desk" }, options);

        string text = ExportedPdf.Latin1(file);
        FileSignature signature = SigningKit.Find(file).Single();
        Assert.AreEqual("/Type/Sig/Filter/Adobe.PPKLite/SubFilter/ETSI.CAdES.detached", signature.Dictionary);
        Assert.AreEqual(file.Length, signature.End);
        Assert.Contains("/M(D:20261220080600Z)/Reason(Approved)/Location(Here)/ContactInfo(desk)>>", text);

        // The field and the dictionary are top-level objects also when the others are in object streams.
        Match field = Regex.Match(text, @"(\d+) 0 obj\n<</Type/Annot/Subtype/Widget/FT/Sig/T\(Signature1\)/TU\(Signature\)/V (\d+) 0 R/Rect\[0 0 0 0\]/F 132/P (\d+) 0 R", RegexOptions.CultureInvariant);
        Assert.IsTrue(field.Success);
        Assert.Contains("\n" + field.Groups[2].Value + " 0 obj\n<</Type/Sig/", text);
        if (!objectStreams)
        {
            ReachabilityCheck.AssertAllReachable(file);
            Assert.Contains("<</Fields[" + field.Groups[1].Value + " 0 R]/SigFlags 3>>", text);
            Assert.IsTrue(Regex.IsMatch(text, @"/Type/Catalog.*/AcroForm \d+ 0 R", RegexOptions.CultureInvariant));
            Assert.AreEqual(1, Regex.Count(text, @"/Annots\[[^\]]*\b" + field.Groups[1].Value + " 0 R", RegexOptions.CultureInvariant));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-461")]
    public void TaggedFile_HasTheWidgetInAFormElement_UnlessItIsPdf20()
    {
        string pdf17 = ExportedPdf.Latin1(SigningKit.Sign(SigningParts.Options()));
        Assert.AreEqual(1, Regex.Count(pdf17, "/S/Form/", RegexOptions.CultureInvariant));
        Assert.IsTrue(Regex.IsMatch(pdf17, @"/Subtype/Widget[^>]*/StructParent \d+>>", RegexOptions.CultureInvariant));

        string pdf20 = ExportedPdf.Latin1(SigningKit.Sign(SigningParts.Options(), TestDeck.Plain with { Compliance = PdfCompliance.Pdf20 }));
        Assert.DoesNotContain("/S/Form/", pdf20);
        Assert.IsFalse(Regex.IsMatch(pdf20, "/Subtype/Widget[^>]*/StructParent", RegexOptions.CultureInvariant));
    }

    [TestMethod]
    [Requirement("FR-PDF-462")]
    public void Patches_KeepTheLengthAndCoverEverythingElse()
    {
        using var store = new BlobStore();
        using var spool = new PackageSpool(store);
        string range = "[0 0 0 0" + new string(' ', SignaturePlaceholder.RangePadding) + "]";
        string text = "head" + range + "middle<" + new string('0', 16) + ">tail";
        spool.Write(Encoding.ASCII.GetBytes(text));
        var places = new SignaturePlaceholder(4, 4 + range.Length + 6, 8);
        var patcher = new ByteRangePatcher(spool);

        patcher.PatchRange(places);
        byte[] digest = patcher.Hash(places, HashAlgorithmName.SHA256, default);
        patcher.PatchContents(places, [0xAB, 0xCD], null);
        using var output = new MemoryStream();
        patcher.CopyTo(output, default);

        Assert.AreEqual(SignaturePlaceholder.RangeLength, range.Length);
        string signed = Encoding.ASCII.GetString(output.ToArray());
        Assert.AreEqual(text.Length, signed.Length);
        Assert.StartsWith("head[0 55 73 4 ", signed);
        Assert.EndsWith(" ]middle<ABCD000000000000>tail", signed);
        CollectionAssert.AreEqual(SHA256.HashData(Encoding.ASCII.GetBytes(signed[..55] + signed[73..])), digest);
    }

    [TestMethod]
    [Requirement("FR-PDF-467")]
    public void SignatureThatDoesNotFit_FailsWithTheSizeAndWritesNothing()
    {
        // Certificates of the chain fill the 4,096 bytes.
        PdfSignatureOptions options = SigningParts.Options() with
        {
            Signer = PdfSigner.FromCertificate(SigningParts.RsaSigner, [SigningParts.Issuer, SigningParts.EcSigner, SigningParts.Authority, SigningParts.LargeCertificate]),
            ReservedContentsBytes = 4096,
        };
        using Presentation deck = TestDeck.Create(1);
        using var output = new MemoryStream();

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => deck.SaveAsPdf(output, TestDeck.Plain with { Signature = options }));

        Assert.AreEqual("PS2738", exception.Code.ToString());
        Match needed = Regex.Match(exception.Message, @"It has (\d+) bytes and the room is 4096; set ReservedContentsBytes to at least \1\.", RegexOptions.CultureInvariant);
        Assert.IsTrue(needed.Success, exception.Message);
        Assert.AreEqual(0, output.Length);

        int size = int.Parse(needed.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        _ = SigningKit.Verify(SigningKit.Find(SigningKit.Sign(options with { ReservedContentsBytes = size })).Single());
    }

    [TestMethod]
    [Requirement("FR-PDF-468")]
    [Requirement("FR-PDF-038")]
    public async Task OutputThatCannotSeek_GetsTheSameFile()
    {
        PdfExportOptions options = TestDeck.Plain with { Signature = SigningParts.Options() };
        using Presentation deck = TestDeck.Create(2);
        using var direct = new MemoryStream();
        PdfExportResult result = deck.SaveAsPdf(direct, options);
        using var target = new MemoryStream();
        using (var forward = new ForwardOnlyStream(target))
        {
            _ = deck.SaveAsPdf(forward, options);
        }

        using var asynchronous = new MemoryStream();
        using (var forward = new ForwardOnlyStream(asynchronous, onlyAsync: true))
        {
            _ = await deck.SaveAsPdfAsync(forward, options);
        }

        CollectionAssert.AreEqual(direct.ToArray(), target.ToArray());
        CollectionAssert.AreEqual(direct.ToArray(), asynchronous.ToArray());
        Assert.AreEqual(direct.Length, result.Summary.BytesWritten);
    }

    /// <summary>A spool that leaves memory for a temporary file gives the same bytes.</summary>
    [TestMethod]
    [Requirement("FR-PDF-468")]
    public void LargeFile_IsReadFromTheTemporaryFile()
    {
        using var store = new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = 100 });
        using var spool = new PackageSpool(store);
        byte[] filler = new byte[200_000];
        new Random(7).NextBytes(filler);
        spool.Write(filler);
        spool.Write("<0000>"u8);
        spool.Write(filler);
        Assert.IsTrue(spool.IsInFile);
        var places = new SignaturePlaceholder(0, filler.Length, 2);
        var patcher = new ByteRangePatcher(spool);

        patcher.PatchContents(places, [0x12, 0x34], null);
        using var output = new MemoryStream();
        patcher.CopyTo(output, default);

        CollectionAssert.AreEqual((byte[])[.. filler, .. "<1234>"u8, .. filler], output.ToArray());
        CollectionAssert.AreEqual(SHA512.HashData([.. filler, .. filler]), patcher.Hash(places, HashAlgorithmName.SHA512, default));
    }

    [TestMethod]
    [Requirement("FR-PDF-464")]
    [Requirement("FR-PDF-465")]
    public void Options_WithoutWhatTheLevelNeeds_AreRefused()
    {
        foreach (PdfSignatureOptions options in (List<PdfSignatureOptions>)[
            SigningParts.Options(PadesLevel.BT) with { Timestamp = null },
            SigningParts.Options(PadesLevel.BLT) with { ValidationData = null },
            SigningParts.Options() with { ReservedContentsBytes = 4095 },
            SigningParts.Options() with { ReservedContentsBytes = 262_145 },
            SigningParts.Options() with { Digest = HashAlgorithmName.SHA1 },
            SigningParts.Options() with { Level = (PadesLevel)9 }])
        {
            Assert.Throws<ArgumentException>(new PdfExportOptions { Signature = options }.Validate);
        }
    }

    private sealed class ForwardOnlyStream(Stream target, bool onlyAsync = false) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            Assert.IsFalse(onlyAsync);
        }

        public override Task FlushAsync(System.Threading.CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Assert.IsFalse(onlyAsync);
            target.Write(buffer, offset, count);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, System.Threading.CancellationToken cancellationToken = default)
        {
            return target.WriteAsync(buffer, cancellationToken);
        }
    }
}
