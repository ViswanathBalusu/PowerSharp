// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Privacy;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of the checks of embedded fonts and of the parts of the file (T40.26.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-200")]
public sealed class PackageHealthCheckTests
{
    // An EOT header with the magic number, and an sfnt with an OS/2 table: enough for the permissions.
    private static byte[] Eot(ushort fsType)
    {
        byte[] font = new byte[200];
        BinaryPrimitives.WriteUInt16LittleEndian(font.AsSpan(32), fsType);
        BinaryPrimitives.WriteUInt16LittleEndian(font.AsSpan(34), 0x504C);
        return font;
    }

    private static byte[] Sfnt(ushort fsType)
    {
        byte[] font = new byte[200];
        BinaryPrimitives.WriteUInt32BigEndian(font, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), 1);
        "OS/2"u8.CopyTo(font.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(20), 100);
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(24), 96);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(108), fsType);
        return font;
    }

    private static Presentation WithFont(byte[] font)
    {
        using Presentation source = ScanDecks.Create();
        byte[] file = ObjectDecks.Edit(ObjectDecks.Save(source), static slide => slide, string.Empty, ("ppt/fonts/font1.fntdata", "application/x-fontdata", font));
        file = PiiDeck.EditEntry(file, "ppt/_rels/presentation.xml.rels", static xml => xml.Replace(
            "</Relationships>",
            ObjectDecks.Relationship("rIdFont", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/font", "fonts/font1.fntdata") + "</Relationships>",
            StringComparison.Ordinal));
        file = PiiDeck.EditEntry(file, "ppt/presentation.xml", static xml => xml.Insert(
            xml.IndexOf("<p:defaultTextStyle", StringComparison.Ordinal),
            "<p:embeddedFontLst><p:embeddedFont><p:font typeface=\"Sample\"/><p:regular r:id=\"rIdFont\"/></p:embeddedFont></p:embeddedFontLst>"));
        return ObjectDecks.Load(file);
    }

    [TestMethod]
    [DataRow((ushort)0x0002, 1)]
    [DataRow((ushort)0x0102, 1)]
    [DataRow((ushort)0x0000, 0)]
    [DataRow((ushort)0x0004, 0)]
    [DataRow((ushort)0x0008, 0)]
    [DataRow((ushort)0x000A, 0)]
    public void ARestrictedEmbedding_IsReported(ushort fsType, int count)
    {
        foreach (byte[] font in new[] { Eot(fsType), Sfnt(fsType) })
        {
            using Presentation deck = WithFont(font);

            SecurityScanReport report = deck.Scan(SecurityCheck.EmbeddedFonts);

            Assert.HasCount(count, report.Findings);
            Assert.IsEmpty(report.Gaps);
            Assert.IsTrue(report.Findings.All(static finding => finding.RuleId == "security.restrictedFont" && finding.PartNames.Single() == "/ppt/fonts/font1.fntdata"));
        }
    }

    [TestMethod]
    public void AFontThatCannotBeRead_IsAGap()
    {
        using Presentation deck = WithFont(new byte[20]);

        SecurityScanReport report = deck.Scan(SecurityCheck.EmbeddedFonts);

        Assert.IsEmpty(report.Findings);
        Assert.HasCount(1, report.Gaps);
    }

    [TestMethod]
    public void APartAboveTheLimit_IsReportedWithItsSize()
    {
        using Presentation source = ScanDecks.Create();
        byte[] file = ObjectDecks.Edit(ObjectDecks.Save(source), static slide => slide, string.Empty, ("ppt/media/big.bin", "application/octet-stream", new byte[300_000]));
        using Presentation deck = ObjectDecks.Load(file);

        SecurityScanReport report = deck.ScanSecurity(new ScanOptions { Checks = [SecurityCheck.PackageHealth], MaxPartBytes = 299_999 });

        SecurityFinding finding = report.Findings.Single(static finding => finding.RuleId == "security.oversizedPart");
        Assert.AreEqual("/ppt/media/big.bin", finding.PartNames.Single());
        Assert.AreEqual("300000", finding.Value("bytes"));
        Assert.IsFalse(deck.ScanSecurity().Findings.Any(static finding => finding.RuleId == "security.oversizedPart"));
    }

    [TestMethod]
    [Requirement("FR-ENH-203")]
    public void WhatTheLoadRepaired_IsReportedWithItsCode()
    {
        using Presentation source = ScanDecks.Create();
        var buffer = new MemoryStream();
        buffer.Write(ObjectDecks.Save(source));
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            // Two entries with one name: a consumer may read the other one than this library.
            using Stream entry = zip.CreateEntry("ppt/slides/slide1.xml").Open();
            entry.Write("<other/>"u8);
        }

        using Presentation deck = ObjectDecks.Load(buffer.ToArray());

        IReadOnlyList<SecurityFinding> findings = deck.Scan(SecurityCheck.PackageHealth).Findings;

        Assert.IsTrue(findings.Any(static finding => finding is { RuleId: "security.malformedPart", SourceCode: "PS0612" }), string.Join(", ", findings.Select(static finding => finding.SourceCode)));
    }

    [TestMethod]
    public void AHealthyFile_HasNoFinding()
    {
        using Presentation source = ScanDecks.Create();
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Save(source));

        Assert.IsEmpty(deck.Scan(SecurityCheck.PackageHealth).Findings);
    }
}
