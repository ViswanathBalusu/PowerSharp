// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Profiles;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>T27.21.05: the time-stamp over the whole document, and signatures together with profiles and encryption.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DocumentTimestampUpdateTests
{
    [TestMethod]
    [Requirement("FR-PDF-466")]
    [DataRow(false, "SHA256")]
    [DataRow(true, "SHA384")]
    public void Timestamp_CoversTheFileWithItsSecurityStore(bool objectStreams, string hashName)
    {
        var hash = new HashAlgorithmName(hashName);
        byte[] file = SigningKit.Sign(
            SigningParts.Options(PadesLevel.BLTA) with { Digest = hash }, TestDeck.Plain with { Compression = TestDeck.Plain.Compression with { ObjectStreams = objectStreams } });

        List<FileSignature> signatures = SigningKit.Find(file);
        Assert.HasCount(2, signatures);
        _ = SigningKit.Verify(signatures[0]);
        Assert.AreEqual("/Type/DocTimeStamp/Filter/Adobe.PPKLite/SubFilter/ETSI.RFC3161", signatures[1].Dictionary);
        Assert.AreEqual(file.Length, signatures[1].End);
        Assert.Contains("/Type/DSS", ExportedPdf.Latin1(signatures[1].Covered));
        Assert.IsTrue(Rfc3161TimestampToken.TryDecode(signatures[1].Contents, out Rfc3161TimestampToken? token, out _));
        Assert.IsTrue(token.VerifySignatureForHash(CryptographicOperations.HashData(hash, signatures[1].Covered), hash, out _));

        // The field waits without a value in the signed file and gets it in the update.
        string text = ExportedPdf.Latin1(file);
        MatchCollection fields = Regex.Matches(text, @"(\d+) 0 obj\n<</Type/Annot/Subtype/Widget/FT/Sig/T\(Signature2\)/TU\(Document time-stamp\)(/V \d+ 0 R)?", RegexOptions.CultureInvariant);
        Assert.HasCount(2, fields);
        Assert.AreEqual(fields[0].Groups[1].Value, fields[1].Groups[1].Value);
        Assert.IsFalse(fields[0].Groups[2].Success);
        Assert.IsTrue(fields[1].Groups[2].Success);
        Assert.IsLessThan(signatures[0].End, fields[0].Index);
        Assert.IsGreaterThan(signatures[0].End, fields[1].Index);
    }

    [TestMethod]
    [Requirement("FR-PDF-469")]
    [DataRow("pdfa-1b")]
    [DataRow("pdfa-2b")]
    [DataRow("pdfa-2a+pdfua-1")]
    [DataRow("pdfa-3u")]
    [DataRow("pdfa-4")]
    [DataRow("pdfua-1")]
    [DataRow("pdfua-2")]
    public void EveryProfile_CanBeSigned(string compliance)
    {
        PdfExportOptions options = TestDeck.Plain with { Compliance = PdfCompliance.Parse(compliance), Metadata = new PdfMetadataOptions { Title = "T", Language = "en" } };
        byte[] file = SigningKit.Sign(SigningParts.Options(PadesLevel.BLTA), options);

        _ = SigningKit.Verify(SigningKit.Find(file)[0]);
        SignedFileCheck.AssertReadable(file, pages: 2);
        Assert.AreEqual(compliance == "pdfa-1b" ? 2 : 0, Regex.Count(ExportedPdf.Latin1(file)[..(int)SigningKit.Find(file)[0].End], "/Subtype/Widget[^>]*/AP<</N ", RegexOptions.CultureInvariant));
    }

    [TestMethod]
    [Requirement("FR-PDF-469")]
    [Requirement("FR-PDF-371")]
    public void EncryptedFile_HasASignatureThatIsNotEncrypted()
    {
        using var password = SecretValue.FromChars("owner-word");
        PdfExportOptions options = TestDeck.Plain with { Encryption = new PdfEncryptionOptions { OwnerPassword = password } };
        byte[] file = SigningKit.Sign(SigningParts.Options(PadesLevel.BLTA) with { Reason = "Approved" }, options);

        _ = SigningKit.Verify(SigningKit.Find(file)[0]);
        SignedFileCheck.AssertReadable(file, pages: 2);
        string text = ExportedPdf.Latin1(file);
        Assert.DoesNotContain("(Approved)", text);
        Assert.AreEqual(3, Regex.Count(text, @"/Encrypt \d+ 0 R", RegexOptions.CultureInvariant));
    }
}
