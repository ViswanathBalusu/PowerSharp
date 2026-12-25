// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Security;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="CryptFilter"/>, <see cref="ExternalStreams"/> and <see cref="PdfStreamDecoder"/> (T31.04.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-070")]
[Requirement("FR-IMP-072")]
[Requirement("FR-IMP-400")]
public sealed class CryptFilterTests
{
    private readonly FilterTestContext _context = new();

    // A store over one stream object, with the number of the encryption vectors.
    private PdfObjectStore Store(string entries, byte[] data)
    {
        PdfReference reference = EncryptionVector.Object;
        string head = string.Create(CultureInfo.InvariantCulture, $"{reference.ObjectNumber} {reference.Generation} obj << {entries} /Length {data.Length} >> stream\n");
        byte[] file = [.. Encoding.Latin1.GetBytes(head), .. data, .. "\nendstream endobj"u8];
        return new PdfObjectStore(file, new Locator(), _context.Guard, _context.Limits);
    }

    private static PdfStream Stream(PdfObjectStore store)
    {
        return store.Resolve(EncryptionVector.Object).AsStream()!;
    }

    private static string Text(PdfDecodedData data)
    {
        return Encoding.Latin1.GetString(data.Data.Span);
    }

    [TestMethod]
    [DataRow("/Filter /Crypt", null)]
    [DataRow("/Filter [/Crypt /FlateDecode] /DecodeParms [<< /Name /Identity >> null]", "Identity")]
    [DataRow("/Filter [/Crypt] /DecodeParms << /Name /Own >>", "Own")]
    [DataRow("/Filter /Crypt /DecodeParms [<< /Name (Own) >>]", null)]
    public void TryRead_GivesTheName(string entries, string? name)
    {
        Assert.IsTrue(CryptFilter.TryRead(_context.Dictionary($"<< {entries} >>"), EncryptionVector.Direct, out PdfName? actual));
        Assert.AreEqual(name, actual?.Text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/Filter /FlateDecode")]
    [DataRow("/Filter [/FlateDecode /Crypt]")]
    [DataRow("/Filter []")]
    [DataRow("/Filter (Crypt)")]
    public void TryRead_WithoutTheFilter(string entries)
    {
        Assert.IsFalse(CryptFilter.TryRead(_context.Dictionary($"<< {entries} >>"), EncryptionVector.Direct, out _));
    }

    [TestMethod]
    public void NamedAndIdentityFilters_AreDecodedThroughTheStore()
    {
        const string Encryption = "<< /V 4 /CF << /Rc << /CFM /V2 >> /Aes << /CFM /AESV2 >> >> /StmF /Rc /StrF /Identity >>";
        byte[] hex = Encoding.ASCII.GetBytes(Convert.ToHexString("plain"u8) + ">");
        (string Entries, byte[] Data, string Expected)[] cases =
        [
            (string.Empty, EncryptionVector.R3.CipherBytes, EncryptionVector.Text),
            ("/Filter [/Crypt] /DecodeParms [<< /Name /Aes >>]", EncryptionVector.R4.CipherBytes, EncryptionVector.Text),
            ("/Filter [/Crypt /AHx] /DecodeParms [<< /Name /Identity >> null]", hex, "plain"),
            ("/Filter [/Crypt /AHx]", hex, "plain"),
        ];
        foreach ((string entries, byte[] data, string expected) in cases)
        {
            PdfObjectStore store = Store(entries, data);
            var filters = CryptFilterSet.Read(_context.Dictionary(Encryption), 4, EncryptionVector.Direct);
            using var decryptor = new ObjectDecryptor(EncryptionVector.R4.KeyBytes, filters, true, _context.Guard, store.Resolve);
            store.SetDecryptor(decryptor, null);

            PdfDecodedData result = new PdfStreamDecoder(store).Decode(Stream(store));

            Assert.AreEqual(expected, Text(result), entries);
            Assert.AreEqual(PdfDecodeStatus.Complete, result.Status, entries);
        }

        Assert.AreEqual(0, _context.Count("PS3105"));
        Assert.AreEqual(0, _context.Count("PS3106"));
    }

    [TestMethod]
    [DataRow("/F (data.hex)")]
    [DataRow("/F << /Type /Filespec /F (other) /UF (data.hex) >>")]
    public void ExternalStreams_AreReadThroughTheResolver(string entries)
    {
        PdfObjectStore store = Store(entries + " /Filter /Unknown /FFilter [/AHx /LZW] /FDecodeParms [null << /EarlyChange 1 >>]", "local"u8.ToArray());
        var requests = new List<ResourceRequest>();
        IResourceResolver resolver = ResourceResolvers.Callback((request, _) =>
        {
            requests.Add(request);

            // Section 7.4.4.2, example 1: the codes 256 45 258 258 65 259 66 257.
            return new(new ResourceResolution.Provided(ResourceContent.FromBytes("800B6050220C0C8501>"u8.ToArray(), null)));
        });
        using var blobs = new BlobStore();
        using var cache = new ResourceCache();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var service = new ResourceResolutionService(
            new ResourceResolutionOptions { Resolver = resolver, BaseUri = new Uri("https://example.invalid/files/") }, scope, blobs, cache);
        var decoder = new PdfStreamDecoder(store, new ExternalStreams(store, service, blobs));

        PdfDecodedData result = decoder.Decode(Stream(store));

        Assert.AreEqual("2D2D2D2D2D412D2D2D42", Convert.ToHexString(result.Data.Span));
        Assert.AreEqual(1, requests.Count);
        Assert.AreEqual("data.hex", requests[0].Target);
        Assert.AreEqual(ResourcePurpose.Import, requests[0].Purpose);
        Assert.AreEqual(0, _context.Count("PS3105"));
    }

    [TestMethod]
    public void ExternalStreams_WithoutContentAreEmpty()
    {
        PdfObjectStore store = Store("/F (data.hex)", "local"u8.ToArray());
        PdfDecodedData result = new PdfStreamDecoder(store).Decode(Stream(store));

        Assert.AreEqual(0, result.Data.Length);
        Assert.AreEqual(PdfDecodeStatus.Unavailable, result.Status);
        Assert.AreEqual(1, _context.Count("PS3105"));

        // A resolver that denies the target.
        using var blobs = new BlobStore();
        using var cache = new ResourceCache();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var service = new ResourceResolutionService(new ResourceResolutionOptions(), scope, blobs, cache);
        result = new PdfStreamDecoder(store, new ExternalStreams(store, service, blobs)).DecodeImageData(Stream(store));
        Assert.AreEqual(0, result.Data.Length);
        Assert.AreEqual(2, _context.Count("PS3105"));
    }

    [TestMethod]
    public void AFilterNameInF_IsNotAnExternalFile()
    {
        PdfObjectStore store = Store("/F /AHx", "local"u8.ToArray());
        Assert.AreEqual("local", Text(new PdfStreamDecoder(store).Decode(Stream(store))));
        Assert.AreEqual(0, _context.Count("PS3105"));
    }

    private sealed class Locator : IPdfObjectLocator
    {
        public int Size => EncryptionVector.Object.ObjectNumber + 1;

        public PdfXrefEntry GetEntry(int objectNumber)
        {
            return objectNumber == EncryptionVector.Object.ObjectNumber ? PdfXrefEntry.InUse(0, EncryptionVector.Object.Generation) : PdfXrefEntry.Free;
        }
    }
}
