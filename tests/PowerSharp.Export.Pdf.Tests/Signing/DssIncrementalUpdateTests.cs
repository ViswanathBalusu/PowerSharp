// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>T27.21.04: the incremental update with the document security store.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-465")]
[Requirement("FR-PDF-039")]
public sealed class DssIncrementalUpdateTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Update_FollowsTheSignedFile_WhichStaysValid(bool objectStreams)
    {
        var chains = new List<string[]>();
        PdfSignatureOptions options = SigningParts.Options(PadesLevel.BLT) with
        {
            ValidationData = (chain, _) =>
            {
                chains.Add([.. chain.Select(static item => item.Subject)]);
                return ValueTask.FromResult(new PdfValidationData([SigningParts.Issuer.RawData, SigningParts.Issuer.RawData], ["ocsp"u8.ToArray()], ["crl"u8.ToArray()]));
            },
        };

        byte[] file = SigningKit.Sign(options, TestDeck.Plain with { Compression = TestDeck.Plain.Compression with { ObjectStreams = objectStreams } });

        Assert.HasCount(2, chains);
        CollectionAssert.AreEqual((string[])["CN=Test Signer RSA", "CN=Test Issuer"], chains[0]);
        CollectionAssert.AreEqual((string[])["CN=Test Time Authority"], chains[1]);

        FileSignature signature = SigningKit.Find(file).Single();
        _ = SigningKit.Verify(signature);
        Assert.IsLessThan(file.Length, signature.End);
        string text = ExportedPdf.Latin1(file);
        Assert.EndsWith("%%EOF\n", text[..(int)signature.End]);

        // The last section leads to the one of the signed file.
        List<string> starts = [.. Regex.Matches(text, @"startxref\n(\d+)\n%%EOF\n", RegexOptions.CultureInvariant).Select(static match => match.Groups[1].Value)];
        Assert.HasCount(2, starts);
        string update = text[(int)signature.End..];
        Assert.Contains("/Prev " + starts[0], update);
        Assert.AreEqual(objectStreams, update.Contains("/Type/XRef", StringComparison.Ordinal));
        Assert.AreEqual(!objectStreams, update.Contains("\nxref\n0 1\n0000000000 65535 f \n1 1\n", StringComparison.Ordinal));

        // The certificates of the signature and of its time-stamp, and the values of the callback, each once.
        Match store = Regex.Match(update, @"<</Type/DSS/Certs\[(.*?)\]/OCSPs\[(.*?)\]/CRLs\[(.*?)\]>>", RegexOptions.CultureInvariant);
        Assert.IsTrue(store.Success);
        List<byte[]> certificates = Streams(file, store.Groups[1].Value);
        CollectionAssert.AreEquivalent(
            (string[])[Convert.ToHexString(SigningParts.RsaSigner.RawData), Convert.ToHexString(SigningParts.Issuer.RawData), Convert.ToHexString(SigningParts.Authority.RawData)],
            certificates.Select(Convert.ToHexString).ToArray());
        CollectionAssert.AreEqual("ocsp"u8.ToArray(), Streams(file, store.Groups[2].Value).Single());
        CollectionAssert.AreEqual("crl"u8.ToArray(), Streams(file, store.Groups[3].Value).Single());
    }

    /// <summary>The importer, which shares no code with the writer, finds every object through the chain of sections.</summary>
    [TestMethod]
    [DataRow(false, PadesLevel.BLT)]
    [DataRow(true, PadesLevel.BLT)]
    [DataRow(false, PadesLevel.BLTA)]
    [DataRow(true, PadesLevel.BLTA)]
    public void SectionChain_IsReadWithoutRepair(bool objectStreams, PadesLevel level)
    {
        byte[] file = SigningKit.Sign(SigningParts.Options(level), TestDeck.Plain with { Compression = TestDeck.Plain.Compression with { ObjectStreams = objectStreams } });

        SignedFileCheck.AssertReadable(file, pages: 2);
        string text = ExportedPdf.Latin1(file);

        // The first half of the identifier is the one of the file, the second one is new in every revision.
        List<string> identifiers = [.. Regex.Matches(text, "/ID\\[<(\\w+)><(\\w+)>\\]", RegexOptions.CultureInvariant).Select(static match => match.Groups[1].Value + " " + match.Groups[2].Value)];
        Assert.HasCount(level == PadesLevel.BLT ? 2 : 3, identifiers);
        Assert.HasCount(identifiers.Count, identifiers.Distinct());
        Assert.HasCount(1, identifiers.Select(static item => item.Split(' ')[0]).Distinct());
    }

    private static List<byte[]> Streams(byte[] file, string references)
    {
        List<(int Number, string Dictionary, byte[] Data)> streams = ExportedPdf.TopLevelStreams(file);
        return [.. Regex.Matches(references, @"(\d+) 0 R", RegexOptions.CultureInvariant)
            .Select(match => streams.Single(stream => stream.Number == int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Data)];
    }
}
