using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the corpus privacy scan and the review workflow (T36.02.07, FR-TST-073, FR-TST-074). The fixtures are built
/// byte by byte with <see cref="ZipBuilder"/> and <see cref="CfbBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PrivacyScanTests
{
    private const string Team = "team-authored";
    private const string RelationshipsType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // ----- OOXML -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_WithoutPersonalData_HasNoFindings()
    {
        byte[] file = CorpusFixtures.Pptx("Quarterly results 2026 and the numbers 1234567, 2026-12-11 and 100 200", ("docProps/core.xml", CorpusFixtures.Core(null, null)), ("docProps/app.xml", CorpusFixtures.App("Microsoft Office PowerPoint")));

        PrivacyScanResult result = Scan(file);

        Assert.AreEqual(0, result.Findings.Count, Describe(result));
        Assert.IsFalse(result.Rejected);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_AuthorAndLastModifiedBy_AreFlaggedAndMasked()
    {
        byte[] file = CorpusFixtures.Pptx("Hello", ("docProps/core.xml", CorpusFixtures.Core("Jane Doe", "Max Mustermann")));

        PrivacyScanResult result = Scan(file);

        PrivacyFinding author = Single(result, "PRV003");
        PrivacyFinding modified = Single(result, "PRV004");
        Assert.AreEqual("docProps/core.xml", author.Location);
        Assert.AreEqual("author name (dc:creator) J*** D**", author.Message);
        Assert.AreEqual("last-modified-by name (cp:lastModifiedBy) M** M***", modified.Message);
        Assert.IsFalse(author.Rejects);
        Assert.AreEqual(2, result.Findings.Count, Describe(result));
        AssertNoValue(result, "Jane", "Doe", "Mustermann", "Max ");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_EmptyAuthorElements_AreNotFlagged()
    {
        byte[] file = CorpusFixtures.Pptx("Hello", ("docProps/core.xml", CorpusFixtures.Core("  ", string.Empty)));

        Assert.AreEqual(0, Scan(file).Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_CompanyAndManager_AreFlagged()
    {
        byte[] file = CorpusFixtures.Pptx("Hello", ("docProps/app.xml", CorpusFixtures.App("PowerPoint", "Example Corporation", "Erika Musterfrau")));

        PrivacyScanResult result = Scan(file);

        Assert.AreEqual(2, result.Findings.Count(static f => f.Code == "PRV006"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Message == "company name E*** C***"));
        Assert.IsTrue(result.Findings.Any(static f => f.Message == "manager name E*** M***"));
        AssertNoValue(result, "Example", "Corporation", "Erika", "Musterfrau");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_CustomProperties_AreFlaggedByName()
    {
        string custom = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/custom-properties" xmlns:vt="http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes"><property fmtid="{D5CDD505-2E9C-101B-9397-08002B2CF9AE}" pid="2" name="ClientName"><vt:lpwstr>Secret Client</vt:lpwstr></property></Properties>""";
        byte[] file = CorpusFixtures.Pptx("Hello", ("docProps/custom.xml", custom));

        PrivacyScanResult result = Scan(file);

        PrivacyFinding finding = Single(result, "PRV007");
        Assert.AreEqual("docProps/custom.xml", finding.Location);
        Assert.Contains("'ClientName'", finding.Message);
        AssertNoValue(result, "Secret", "Client\"");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_CommentAuthors_AreFlagged()
    {
        string legacy = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:cmAuthorLst xmlns:p="{CorpusFixtures.PresentationNs}"><p:cmAuthor id="0" name="Jane Doe" initials="JD" lastIdx="1" clrIdx="0"/></p:cmAuthorLst>""";
        string modern = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p188:authorLst xmlns:p188="http://schemas.microsoft.com/office/powerpoint/2018/8/main"><p188:author id="{11111111-2222-3333-4444-555555555555}" name="Max Mustermann" userId="S::max@example.com::1" providerId="AD"/></p188:authorLst>""";
        byte[] file = CorpusFixtures.Pptx("Hello", ("ppt/commentAuthors.xml", legacy), ("ppt/authors.xml", modern));

        PrivacyScanResult result = Scan(file);

        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV005" && f.Location == "ppt/commentAuthors.xml" && f.Message == "comment author name J*** D**"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV005" && f.Location == "ppt/authors.xml" && f.Message == "comment author name M** M***"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV005" && f.Location == "ppt/authors.xml" && f.Message.StartsWith("comment author user id", StringComparison.Ordinal)), Describe(result));
        AssertNoValue(result, "Jane", "Mustermann", "max@example.com", "example.com");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_EmailAndPhoneNumbersInText_AreFlaggedAndMasked()
    {
        byte[] file = CorpusFixtures.Pptx("Contact jane.doe@example.com or call +49 30 1234567 or (555) 123-4567 or 0171 2345678 or 555-123-4567");

        PrivacyScanResult result = Scan(file);

        PrivacyFinding email = Single(result, "PRV001");
        Assert.AreEqual("ppt/slides/slide1.xml", email.Location);
        Assert.AreEqual("e-mail address j***@***.com", email.Message);
        string[] phones = [.. result.Findings.Where(static f => f.Code == "PRV002").Select(static f => f.Message)];
        Assert.AreEqual(4, phones.Length, Describe(result));
        Assert.IsTrue(phones.Any(static m => m.EndsWith("+** ** *****67", StringComparison.Ordinal)), Describe(result));
        Assert.IsTrue(phones.Any(static m => m.EndsWith("(***) ***-**67", StringComparison.Ordinal)), Describe(result));
        AssertNoValue(result, "jane", "example", "1234567", "2345678", "123-4567");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    [DataRow("Version 16.0.17928.20114 build 2026-12-11")]
    [DataRow("Revenue 1234567 and 20261211")]
    [DataRow("Pages 10 20 30 40")]
    [DataRow("See https://example.com/a@b or the ratio 3:2")]
    [DataRow("icon@2x.png and chart@3x.svg")]
    public void Pptx_NumbersAndLookalikes_AreNotFlagged(string text)
    {
        PrivacyScanResult result = Scan(CorpusFixtures.Pptx(text.Replace("&", "&amp;", StringComparison.Ordinal)));

        Assert.AreEqual(0, result.Findings.Count, Describe(result));
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_ExternalLinks_AreFlagged()
    {
        string rels = $"""<Relationships xmlns="{CorpusFixtures.PkgRels}"><Relationship Id="rId1" Type="{RelationshipsType}/hyperlink" Target="mailto:jane.doe@example.com" TargetMode="External"/><Relationship Id="rId2" Type="{RelationshipsType}/oleObject" Target="file:///C:/Users/jdoe/Documents/budget.xlsx" TargetMode="External"/><Relationship Id="rId3" Type="{RelationshipsType}/hyperlink" Target="https://example.com/page" TargetMode="External"/><Relationship Id="rId4" Type="{RelationshipsType}/hyperlink" Target="tel:+4930123456" TargetMode="External"/><Relationship Id="rId5" Type="{RelationshipsType}/oleObject" Target="D:\Work\Client\deck.pptx" TargetMode="External"/></Relationships>""";
        byte[] file = CorpusFixtures.Pptx("Hello", ("ppt/slides/_rels/slide1.xml.rels", rels));

        PrivacyScanResult result = Scan(file);

        Assert.AreEqual(1, result.Findings.Count(static f => f.Code == "PRV001"), Describe(result));
        Assert.AreEqual(1, result.Findings.Count(static f => f.Code == "PRV002"), Describe(result));
        Assert.AreEqual(2, result.Findings.Count(static f => f.Code == "PRV008"), Describe(result));
        Assert.IsTrue(result.Findings.Where(static f => f.Code != "PRV010").All(static f => f.Location.StartsWith("ppt/slides/_rels/slide1.xml.rels#rId", StringComparison.Ordinal)), Describe(result));
        Assert.AreEqual(1, result.Findings.Count(static f => f.Code == "PRV010"), "the oleObject link");
        AssertNoValue(result, "jdoe", "budget", "Client", "deck", "example.com/page");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_LocalPathInText_IsFlaggedAndMasked()
    {
        PrivacyScanResult result = Scan(CorpusFixtures.Pptx("Source: C:\\Users\\jdoe\\Desktop\\plan.xlsx"));

        PrivacyFinding finding = Single(result, "PRV008");
        Assert.AreEqual("local file path C:\\U***\\j***\\D***\\p***", finding.Message);
        AssertNoValue(result, "jdoe", "plan");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Pptx_ThumbnailMacrosAndCustomXml_AreFlaggedForReview()
    {
        ZipBuilder builder = new();
        const string Types = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"" + CorpusFixtures.PkgTypes + "\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/><Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/><Override PartName=\"/ppt/slides/slide1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/><Override PartName=\"/ppt/vbaProject.bin\" ContentType=\"application/vnd.ms-office.vbaProject\"/></Types>";
        byte[] baseline = CorpusFixtures.Pptx("Hello", ("[Content_Types].xml", Types));
        using (System.IO.Compression.ZipArchive source = new(new MemoryStream(baseline)))
        {
            foreach (System.IO.Compression.ZipArchiveEntry entry in source.Entries)
            {
                using MemoryStream copy = new();
                using Stream stream = entry.Open();
                stream.CopyTo(copy);
                builder.Add(entry.FullName, copy.ToArray());
            }
        }

        builder.Add("docProps/thumbnail.jpeg", [0xFF, 0xD8, 0xFF, 0xD9]);
        builder.Add("ppt/vbaProject.bin", [1, 2, 3]);
        builder.Add("customXml/item1.xml", CorpusFixtures.Utf8("<root><user>jdoe</user></root>"));

        PrivacyScanResult result = Scan(builder.Build());

        Assert.AreEqual("docProps/thumbnail.jpeg", Single(result, "PRV009").Location);
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV010" && f.Location == "customXml/item1.xml"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV010" && f.Message.Contains("macros", StringComparison.Ordinal)), Describe(result));
        Assert.IsTrue(result.ReviewFindings.Count >= 3);
        Assert.IsFalse(result.Rejected);
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Pptx_ProducedByAspose_IsRejected()
    {
        byte[] app = CorpusFixtures.Pptx("Hello", ("docProps/app.xml", CorpusFixtures.App("Aspose.Slides for .NET")));
        byte[] watermark = CorpusFixtures.Pptx("Evaluation only. Created with Aspose.Slides for .NET.");
        byte[] link = CorpusFixtures.Pptx("Hello", ("ppt/slides/_rels/slide1.xml.rels", $"""<Relationships xmlns="{CorpusFixtures.PkgRels}"><Relationship Id="rId1" Type="{RelationshipsType}/hyperlink" Target="https://products.aspose.com/slides" TargetMode="External"/></Relationships>"""));

        PrivacyScanResult byApp = Scan(app);
        PrivacyScanResult byText = Scan(watermark);
        PrivacyScanResult byLink = Scan(link);

        Assert.IsTrue(byApp.Rejected);
        PrivacyFinding producer = Single(byApp, "PRV020");
        Assert.IsTrue(producer.Rejects);
        Assert.AreEqual("docProps/app.xml", producer.Location);
        Assert.Contains("(ADR-0006, FR-TST-074)", producer.Message);
        Assert.IsTrue(byText.Rejected);
        Assert.AreEqual("PRV021", byText.Findings.Single(static f => f.Rejects).Code);
        Assert.IsTrue(byLink.Rejected);
        Assert.AreEqual("PRV021", byLink.Findings.Single(static f => f.Rejects).Code);
        Assert.Contains("error PRV020", producer.Format("x.pptx"));
        Assert.AreEqual(0, byApp.ReviewFindings.Count);
    }

    // ----- ODF -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Odp_MetaAndAnnotations_AreFlagged()
    {
        const string Meta = "<meta:initial-creator>Jane Doe</meta:initial-creator><dc:creator>Max Mustermann</dc:creator><meta:user-defined meta:name=\"Project\">Falcon</meta:user-defined><meta:generator>LibreOffice/24.8$Linux</meta:generator>";
        const string Body = "<office:presentation><text:p>Mail jane.doe@example.com</text:p><office:annotation><dc:creator>Erika Musterfrau</dc:creator><text:p>note</text:p></office:annotation></office:presentation>";

        PrivacyScanResult result = Scan(CorpusFixtures.Odp(Meta, Body));

        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV003" && f.Location == "meta.xml" && f.Message == "author name (meta:initial-creator) J*** D**"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV004" && f.Location == "meta.xml" && f.Message == "last-modified-by name (dc:creator) M** M***"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV007" && f.Location == "meta.xml" && f.Message == "user-defined property 'Project'"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV005" && f.Location == "content.xml"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV001" && f.Location == "content.xml"), Describe(result));
        Assert.IsFalse(result.Rejected);
        AssertNoValue(result, "Jane", "Mustermann", "Musterfrau", "Falcon", "example.com");
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Odp_GeneratedByAspose_IsRejected()
    {
        PrivacyScanResult result = Scan(CorpusFixtures.Odp("<meta:generator>Aspose.Slides for .NET 24.1</meta:generator>", "<office:presentation/>"));

        Assert.IsTrue(result.Rejected, Describe(result));
        Assert.AreEqual("PRV020", result.Findings.Single(static f => f.Rejects).Code);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Odp_Thumbnail_IsFlagged()
    {
        PrivacyScanResult result = Scan(CorpusFixtures.Odp(string.Empty, "<office:presentation/>", ("Thumbnails/thumbnail.png", [0x89, 0x50, 0x4E, 0x47])));

        Assert.AreEqual("Thumbnails/thumbnail.png", Single(result, "PRV009").Location);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void FlatOdp_IsScannedLikeTheZipForm()
    {
        byte[] file = CorpusFixtures.FlatOdp("<meta:initial-creator>Jane Doe</meta:initial-creator><meta:generator>Aspose.Slides</meta:generator>", "<office:presentation><text:p>Call +49 30 1234567</text:p></office:presentation>");

        PrivacyScanResult result = Scan(file);

        Assert.IsTrue(result.Rejected, Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV003" && f.Location == "(flat XML)"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV002" && f.Location == "(flat XML)"), Describe(result));
    }

    // ----- CFB -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Ppt_SummaryInformation_AuthorsAndCompany_AreFlagged()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", CorpusFixtures.Record(0xF, 0x03E8, []));
        builder.Root.AddStream("\u0005SummaryInformation", CorpusFixtures.SummaryInformation("Jane Doe", "Max Mustermann", "Microsoft PowerPoint", thumbnail: true));
        builder.Root.AddStream("\u0005DocumentSummaryInformation", CorpusFixtures.DocumentSummaryInformation("Example Corporation", "Erika Musterfrau", userDefined: 2));
        builder.Root.AddStream("Current User", CorpusFixtures.CurrentUser("Max Mustermann"));

        PrivacyScanResult result = Scan(builder.Build());

        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV003" && f.Message == "author name J*** D**"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV004" && f.Message == "last-modified-by name M** M***" && f.Location == "SummaryInformation"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV004" && f.Location == "Current User"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV006" && f.Message == "company name E*** C***"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV006" && f.Message == "manager name E*** M***"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV007" && f.Message.StartsWith("2 custom", StringComparison.Ordinal)), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV009"), Describe(result));
        Assert.IsFalse(result.Rejected);
        AssertNoValue(result, "Jane", "Mustermann", "Example", "Musterfrau");
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Ppt_ApplicationNamesAspose_IsRejected()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", CorpusFixtures.Record(0xF, 0x03E8, []));
        builder.Root.AddStream("\u0005SummaryInformation", CorpusFixtures.SummaryInformation(null, null, "Aspose.Slides for .NET"));

        PrivacyScanResult result = Scan(builder.Build());

        Assert.IsTrue(result.Rejected, Describe(result));
        Assert.AreEqual("PRV020", result.Findings.Single(static f => f.Rejects).Code);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Ppt_TextAndCommentsInThePowerPointDocument_AreScanned()
    {
        byte[] text = [.. CorpusFixtures.Record(0, 0x0FA0, Encoding.Unicode.GetBytes("Write to jane.doe@example.com"))];
        byte[] comment = CorpusFixtures.Record(0xF, 0x2EE0, [.. CorpusFixtures.CString(0, "Jane Doe"), .. CorpusFixtures.CString(1, "JD")]);
        CfbBuilder builder = new();
        builder.Root.AddStream("PowerPoint Document", CorpusFixtures.Record(0xF, 0x03E8, [.. text, .. comment]));

        PrivacyScanResult result = Scan(builder.Build());

        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV001" && f.Location == "PowerPoint Document"), Describe(result));
        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV005" && f.Location == "PowerPoint Document"), Describe(result));
        AssertNoValue(result, "jane", "Jane", "example.com");
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Ppt_EncryptedOoxml_IsFlaggedBecauseItCannotBeScanned()
    {
        CfbBuilder builder = new(CfbVersion.V4);
        builder.Root.AddStream("EncryptionInfo", [4, 0, 4, 0, 0x40, 0, 0, 0]);
        builder.Root.AddStream("EncryptedPackage", new byte[5000]);

        PrivacyScanResult result = Scan(builder.Build());

        Assert.AreEqual("PRV050", Single(result, "PRV050").Code);
        Assert.IsFalse(result.Rejected);
    }

    // ----- general -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Scan_IsDeterministic_AndFindingsAreSorted()
    {
        byte[] file = CorpusFixtures.Pptx("Mail a@example.com and b@example.org, call +49 30 1234567", ("docProps/core.xml", CorpusFixtures.Core("Jane Doe", "Max Mustermann")), ("docProps/app.xml", CorpusFixtures.App("PowerPoint", "Example Corporation")));

        PrivacyScanResult first = Scan(file);
        PrivacyScanResult second = Scan(file);

        CollectionAssert.AreEqual(first.Findings.ToArray(), second.Findings.ToArray());
        string[] keys = [.. first.Findings.Select(static f => f.Code + "|" + f.Location + "|" + f.Message)];
        CollectionAssert.AreEqual(keys.Order(StringComparer.Ordinal).ToArray(), keys);
        Assert.IsGreaterThan(4, first.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Scan_ManyFindings_AreCappedAndCounted()
    {
        StringBuilder text = new();
        for (int i = 0; i < 40; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{(char)('a' + (i % 26))}ser@example.{(i < 26 ? "com" : "org")} ");
        }

        PrivacyScanResult result = Scan(CorpusFixtures.Pptx(text.ToString()));

        Assert.AreEqual(PrivacyCollector.MaxPerCode, result.Findings.Count(static f => f.Code == "PRV001"));
        PrivacyFinding omitted = Single(result, "PRV099");
        Assert.Contains("15 more PRV001 findings are not listed", omitted.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Scan_ZipWithTheSameValueTwice_ReportsItOncePerLocation()
    {
        PrivacyScanResult result = Scan(CorpusFixtures.Pptx("a@example.com and a@example.com"));

        Assert.AreEqual(1, result.Findings.Count(static f => f.Code == "PRV001"));
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Scan_UnreadableAndForeignFiles_DoNotThrow()
    {
        byte[] truncated = CorpusFixtures.Pptx("Hello", ("docProps/core.xml", CorpusFixtures.Core("Jane Doe", null)));
        byte[] brokenXml = CorpusFixtures.Pptx("Hello", ("docProps/core.xml", "<cp:coreProperties"));

        PrivacyScanResult cut = Scan(truncated[..(truncated.Length / 2)]);
        PrivacyScanResult broken = Scan(brokenXml);
        PrivacyScanResult text = Scan(Encoding.UTF8.GetBytes("just some text, not a presentation"));
        PrivacyScanResult empty = Scan([]);

        Assert.IsFalse(cut.Rejected);
        Assert.IsTrue(broken.Findings.Any(static f => f.Code == "PRV090"), Describe(broken));
        Assert.AreEqual(0, text.Findings.Count);
        Assert.AreEqual(0, empty.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Scan_DoctypeInXml_IsNotResolved()
    {
        string core = """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY a SYSTEM "file:///C:/Windows/win.ini">]><cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:creator>&a;</dc:creator></cp:coreProperties>""";

        PrivacyScanResult result = Scan(CorpusFixtures.Pptx("Hello", ("docProps/core.xml", core)));

        Assert.IsTrue(result.Findings.Any(static f => f.Code == "PRV090"), Describe(result));
        Assert.IsFalse(result.Findings.Any(static f => f.Code == "PRV003"), Describe(result));
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Masks_KeepTheKindAndHideTheValue()
    {
        Assert.AreEqual("j***@***.com", PrivacyText.MaskEmail("jane.doe@example.com"));
        Assert.AreEqual("+** ** *****67", PrivacyText.MaskPhone("+49 30 1234567"));
        Assert.AreEqual("J*** D**", PrivacyText.MaskName("Jane Doe"));
        Assert.AreEqual("(empty)", PrivacyText.MaskName("   "));
        Assert.AreEqual("J*** J*** J*** J*** J*** J*** ...", PrivacyText.MaskName("John John John John John John John"));
        Assert.AreEqual("C:\\U***\\j***", PrivacyText.MaskPath("C:\\Users\\jdoe"));
        Assert.IsTrue(PrivacyText.MentionsAspose("Made with ASPOSE.Slides"));
        Assert.IsFalse(PrivacyText.MentionsAspose(null));
        Assert.IsTrue(PrivacyScanner.IsAsposeProducer("Aspose.Slides for .NET"));
        Assert.IsFalse(PrivacyScanner.IsAsposeProducer("PowerPoint"));
        Assert.IsFalse(PrivacyScanner.IsAsposeProducer(null));
    }

    // ----- privacy-scan -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void PrivacyScanCommand_PrintsFindingsForAFile_AndDoesNotFailOnReviewFindings()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("Hello", ("docProps/core.xml", CorpusFixtures.Core("Jane Doe", null))));

        ToolResult result = repo.Run("privacy-scan", file);

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.Contains("a.pptx: warning PRV003: docProps/core.xml: author name (dc:creator) J*** D**", result.Output.Replace('\\', '/'));
        Assert.Contains("corpus privacy-scan: 1 files, 1 findings to review, 0 files rejected, 0 unreadable.", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    [Requirement("FR-TST-074")]
    public void PrivacyScanCommand_Directory_IsOrderedAndSkipsAsposeAndGit()
    {
        using var repo = new CorpusRepo();
        repo.Incoming("b.pptx", CorpusFixtures.Pptx("Hello", ("docProps/core.xml", CorpusFixtures.Core("Jane Doe", null))));
        repo.Incoming("a.pptx", CorpusFixtures.Pptx("Mail jane.doe@example.com"));
        repo.Incoming("sub/c.pptx", CorpusFixtures.Pptx("Hello", ("docProps/app.xml", CorpusFixtures.App("Aspose.Slides"))));
        repo.Incoming("Aspose.Slides/never.pptx", CorpusFixtures.Pptx("Mail jane.doe@example.com"));
        repo.Incoming(".git/hidden.pptx", CorpusFixtures.Pptx("Mail jane.doe@example.com"));

        ToolResult result = repo.Run("privacy-scan", Path.Combine(repo.Root, "incoming"));

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, "an Aspose-produced file fails the run");
        string[] lines = result.Output.TrimEnd().Split('\n');
        Assert.AreEqual(4, lines.Length, result.Output);
        Assert.StartsWith("a.pptx: warning PRV001", lines[0]);
        Assert.StartsWith("b.pptx: warning PRV003", lines[1]);
        Assert.StartsWith("sub/c.pptx: error PRV020", lines[2]);
        Assert.AreEqual("corpus privacy-scan: 3 files, 2 findings to review, 1 files rejected, 0 unreadable.", lines[3]);
        Assert.DoesNotContain("never.pptx", result.Output);
        Assert.DoesNotContain("hidden.pptx", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void PrivacyScanCommand_FileBelowAsposeDirectory_IsNeverRead()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("Aspose.Slides/x.pptx", CorpusFixtures.Pptx("Mail jane.doe@example.com"));

        ToolResult result = repo.Run("privacy-scan", file);

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("ADD005", result.Output);
        Assert.DoesNotContain("PRV001", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void PrivacyScanCommand_MissingTarget_IsAUsageError()
    {
        using var repo = new CorpusRepo();

        ToolResult result = repo.Run("privacy-scan", Path.Combine(repo.Root, "nope.pptx"));

        Assert.AreNotEqual(Cli.Success, result.ExitCode);
        Assert.Contains("privacy-scan target not found", result.Error);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void PrivacyScanCommand_NeedsNoCorpusDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ps-privacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string file = Path.Combine(directory, "a.pptx");
            File.WriteAllBytes(file, CorpusFixtures.Pptx("Hello"));
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };

            int exitCode = Cli.Run(["privacy-scan", file], output, error, directory);

            Assert.AreEqual(Cli.Success, exitCode, output.ToString() + error.ToString());
            Assert.Contains("1 files, 0 findings to review", output.ToString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ----- add -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Add_PrintsPrivacyFindingsAfterTheSummary_AndRecordsAPendingReview()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("Mail jane.doe@example.com", ("docProps/core.xml", CorpusFixtures.Core("Jane Doe", null))));

        ToolResult result = repo.Add(file, Team, "a", "MIT", "team");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        string[] lines = result.Output.TrimEnd().Split('\n');
        Assert.StartsWith("corpus add: team-authored/a (pptx,", lines[0]);
        Assert.IsTrue(lines.Any(static l => l.Contains("warning PRV001: ppt/slides/slide1.xml: e-mail address j***@***.com", StringComparison.Ordinal)), result.Output);
        Assert.IsTrue(lines.Any(static l => l.Contains("warning PRV003: docProps/core.xml", StringComparison.Ordinal)), result.Output);
        Assert.Contains("2 privacy findings need a maintainer's review before the file enters a subset: check them, then 'privacy-review team-authored/a --reviewer <name> --accept'.", result.Output);
        using JsonDocument manifest = repo.ManifestJson(Team);
        JsonElement review = CorpusRepo.EntryOf(manifest, "team-authored/a").GetProperty("privacyReview");
        Assert.AreEqual(JsonValueKind.Null, review.GetProperty("reviewer").ValueKind);
        Assert.AreEqual(JsonValueKind.Null, review.GetProperty("date").ValueKind);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Add_CleanFile_SaysThatTheReviewIsStillRecorded()
    {
        using var repo = new CorpusRepo();

        ToolResult result = repo.Add(repo.Incoming("a.pptx", CorpusFixtures.Pptx("Hello")), Team, "a", "MIT", "team");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.Contains("the privacy scan found nothing; a maintainer still records the review: 'privacy-review team-authored/a --reviewer <name>'.", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Add_FileProducedByAspose_IsRejectedAndNothingIsWritten()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("Hello", ("docProps/app.xml", CorpusFixtures.App("Aspose.Slides for .NET"))));

        ToolResult result = repo.Add(file, Team, "a", "MIT", "team");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error PRV020: docProps/app.xml", result.Output);
        Assert.Contains("nothing was added (ADR-0006, FR-TST-074)", result.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
        Assert.IsFalse(Directory.Exists(repo.StoreDirectory), "nothing is uploaded");
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Add_ProducerOptionNamingAspose_IsRejected()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("Hello"));

        ToolResult result = repo.Add(file, "public-web", "a", "MIT", "https://example.com/a.pptx", "--producer", "Aspose.Slides");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error PRV020: --producer:", result.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath("public-web")));
    }

    // ----- privacy-review -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_CleanFile_RecordsReviewerAndDateFromTheClock()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));
        TestClock clock = new(new DateTimeOffset(2027, 3, 4, 23, 59, 0, TimeSpan.Zero));
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = PrivacyReviewCommand.Run(id, "  A. Maintainer  ", accept: false, repo.Layout, output, error, clock);

        Assert.AreEqual(Cli.Success, exitCode, output.ToString() + error.ToString());
        Assert.AreEqual("corpus privacy-review: team-authored/a reviewed by A. Maintainer on 2027-03-04 (0 findings checked); it may enter subsets.\n", output.ToString());
        using JsonDocument manifest = repo.ManifestJson(Team);
        JsonElement review = CorpusRepo.EntryOf(manifest, id).GetProperty("privacyReview");
        Assert.AreEqual("A. Maintainer", review.GetProperty("reviewer").GetString());
        Assert.AreEqual("2027-03-04", review.GetProperty("date").GetString());
        Assert.AreEqual(Cli.Success, repo.Run("validate").ExitCode);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_ThroughTheCli_UsesTodayInUtc()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));

        ToolResult result = repo.Run("privacy-review", id, "--reviewer", "A. Maintainer");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        using JsonDocument manifest = repo.ManifestJson(Team);
        string date = CorpusRepo.EntryOf(manifest, id).GetProperty("privacyReview").GetProperty("date").GetString()!;
        Assert.AreEqual(DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), date);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_FileWithFindings_NeedsAcceptAndLeavesTheManifestAlone()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Mail jane.doe@example.com"));
        string before = repo.ManifestText(Team);

        ToolResult refused = repo.Run("privacy-review", id, "--reviewer", "A. Maintainer");
        string afterRefusal = repo.ManifestText(Team);
        ToolResult accepted = repo.Run("privacy-review", id, "--reviewer", "A. Maintainer", "--accept");

        Assert.AreEqual(Cli.ValidationFailed, refused.ExitCode, refused.Output);
        Assert.Contains(id + ": warning PRV001: ppt/slides/slide1.xml: e-mail address j***@***.com", refused.Output);
        Assert.Contains("error PRV035: 1 findings need a decision; check each one in the file, then run the command again with --accept", refused.Output);
        Assert.Contains("corpus privacy-review: nothing was changed.", refused.Output);
        Assert.AreEqual(before, afterRefusal);
        Assert.AreEqual(Cli.Success, accepted.ExitCode, accepted.Output + accepted.Error);
        Assert.Contains("(1 findings checked)", accepted.Output);
        Assert.AreNotEqual(before, repo.ManifestText(Team));
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_NeedsAReviewerName()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));

        ToolResult missing = repo.Run("privacy-review", id);
        ToolResult blank = repo.Run("privacy-review", id, "--reviewer", "   ");

        Assert.AreEqual(Cli.UsageError, missing.ExitCode);
        Assert.Contains("privacy-review needs --reviewer <name>", missing.Error);
        Assert.AreEqual(Cli.UsageError, blank.ExitCode);
        using JsonDocument manifest = repo.ManifestJson(Team);
        Assert.AreEqual(JsonValueKind.Null, CorpusRepo.EntryOf(manifest, id).GetProperty("privacyReview").GetProperty("reviewer").ValueKind);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_UnknownRetiredAndAlreadyReviewed_AreRefused()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));
        string retiredId = AddAndCache(repo, "b", CorpusFixtures.Pptx("Other"));
        Assert.AreEqual(Cli.Success, repo.Run("retire", retiredId, "--reason", "gone").ExitCode);

        ToolResult unknown = repo.Run("privacy-review", "team-authored/zzz", "--reviewer", "M");
        ToolResult retired = repo.Run("privacy-review", retiredId, "--reviewer", "M");
        Assert.AreEqual(Cli.Success, repo.Run("privacy-review", id, "--reviewer", "M").ExitCode);
        ToolResult twice = repo.Run("privacy-review", id, "--reviewer", "N");

        Assert.AreEqual(Cli.ValidationFailed, unknown.ExitCode);
        Assert.Contains("error PRV031: the id 'team-authored/zzz' is not in the corpus", unknown.Output);
        Assert.Contains("error PRV032", retired.Output);
        Assert.Contains("error PRV036: 'team-authored/a' was already reviewed by M", twice.Output);
        using JsonDocument manifest = repo.ManifestJson(Team);
        Assert.AreEqual("M", CorpusRepo.EntryOf(manifest, id).GetProperty("privacyReview").GetProperty("reviewer").GetString());
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_FileNotInTheCache_AsksForFetch()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("Hello"));
        Assert.AreEqual(Cli.Success, repo.Add(file, Team, "a", "MIT", "team").ExitCode);

        ToolResult result = repo.Run("privacy-review", "team-authored/a", "--reviewer", "M");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error PRV033", result.Output);
        Assert.Contains("run 'fetch' first", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Review_CachedFileWithAnotherHash_IsRefused()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));
        string sha = ShaOf(repo, id);
        File.WriteAllBytes(CorpusCache.Of(repo.Layout).PathOf(sha), CorpusFixtures.Pptx("Tampered"));

        ToolResult result = repo.Run("privacy-review", id, "--reviewer", "M");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error PRV034", result.Output);
        using JsonDocument manifest = repo.ManifestJson(Team);
        Assert.AreEqual(JsonValueKind.Null, CorpusRepo.EntryOf(manifest, id).GetProperty("privacyReview").GetProperty("reviewer").ValueKind);
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Review_FileProducedByAspose_IsNeverAccepted()
    {
        using var repo = new CorpusRepo();
        byte[] asposeFile = CorpusFixtures.Pptx("Hello", ("docProps/app.xml", CorpusFixtures.App("Aspose.Slides")));
        string sha = CorpusRepo.Sha256Of(asposeFile);
        repo.WriteManifest(Team, CorpusRepo.Entry("team-authored/x", sha));
        PlaceInCache(repo, sha, asposeFile);

        ToolResult result = repo.Run("privacy-review", "team-authored/x", "--reviewer", "M", "--accept");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error PRV020", result.Output);
        Assert.Contains("was produced by Aspose software and is never accepted", result.Output);
        using JsonDocument manifest = repo.ManifestJson(Team);
        Assert.AreEqual(JsonValueKind.Null, CorpusRepo.EntryOf(manifest, "team-authored/x").GetProperty("privacyReview").GetProperty("reviewer").ValueKind);
    }

    // ----- privacy-check -----

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Check_SubsetListingAPendingEntry_Fails_UntilTheReviewIsRecorded()
    {
        using var repo = new CorpusRepo();
        string id = AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));
        string other = AddAndCache(repo, "b", CorpusFixtures.Pptx("World"));
        Assert.AreEqual(Cli.Success, repo.Run("privacy-review", other, "--reviewer", "M").ExitCode);
        repo.WriteText("corpus/subsets/m0-smoke.txt", "# smoke\n" + id + "\n" + other + "\n");

        ToolResult pending = repo.Run("privacy-check");
        Assert.AreEqual(Cli.ValidationFailed, pending.ExitCode, pending.Output);
        Assert.Contains("corpus/subsets/m0-smoke.txt: error PRV040: the subset 'm0-smoke' lists 'team-authored/a', whose privacy review is pending", pending.Output);
        Assert.DoesNotContain("'team-authored/b'", pending.Output);
        Assert.Contains("corpus privacy-check: 1 subsets, 2 members, 1 errors.", pending.Output);

        Assert.AreEqual(Cli.Success, repo.Run("privacy-review", id, "--reviewer", "M").ExitCode);
        ToolResult reviewed = repo.Run("privacy-check");

        Assert.AreEqual(Cli.Success, reviewed.ExitCode, reviewed.Output);
        Assert.AreEqual("corpus privacy-check: 1 subsets, 2 members, 0 errors.\n", reviewed.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Check_PendingEntryOutsideEverySubset_IsFine()
    {
        using var repo = new CorpusRepo();
        AddAndCache(repo, "a", CorpusFixtures.Pptx("Hello"));

        ToolResult result = repo.Run("privacy-check");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.Contains("0 subsets, 0 members, 0 errors", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-074")]
    public void Check_EntryWithAnAsposeProducer_Fails()
    {
        using var repo = new CorpusRepo();
        repo.WriteManifest("public-web", CorpusRepo.Entry("public-web/x", CorpusRepo.Sha256Of([1]), "MIT", "https://example.com/x", producer: "Aspose.Slides for .NET", reviewed: true));

        ToolResult result = repo.Run("privacy-check");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error PRV041: public-web/x: the producer names Aspose software", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-073")]
    public void Check_InvalidManifests_AreReported()
    {
        using var repo = new CorpusRepo();
        repo.WriteText("corpus/manifest/broken.json", "{");

        ToolResult result = repo.Run("privacy-check");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode);
        Assert.Contains("the manifests are not valid; run 'validate' and fix them first", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Help_ListsThePrivacyCommandsAndCodes()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["help"], output, error, Environment.CurrentDirectory);

        Assert.AreEqual(Cli.Success, exitCode);
        foreach (string text in new[] { "  privacy-scan <file|dir>", "  privacy-review <id> --reviewer <name> [--accept]", "  privacy-check", "PRV001", "PRV040", "PRV041" })
        {
            Assert.Contains(text, output.ToString());
        }
    }

    private static PrivacyScanResult Scan(byte[] file)
    {
        using MemoryStream stream = new(file);
        return PrivacyScanner.Scan(stream);
    }

    private static PrivacyFinding Single(PrivacyScanResult result, string code)
    {
        IEnumerable<PrivacyFinding> matches = result.Findings.Where(f => f.Code == code);
        Assert.AreEqual(1, matches.Count(), Describe(result));
        return matches.Single();
    }

    private static string Describe(PrivacyScanResult result)
    {
        return string.Join("\n", result.Findings.Select(static f => f.Format("file")));
    }

    private static void AssertNoValue(PrivacyScanResult result, params string[] values)
    {
        foreach (PrivacyFinding finding in result.Findings)
        {
            foreach (string value in values)
            {
                Assert.DoesNotContain(value, finding.Message, finding.Format("file"));
            }
        }
    }

    /// <summary>Adds a team file through <c>add</c> and puts the file in the cache, as <c>fetch</c> would.</summary>
    private static string AddAndCache(CorpusRepo repo, string name, byte[] content)
    {
        string file = repo.Incoming(name + ".pptx", content);
        ToolResult added = repo.Add(file, Team, name, "MIT", "team");
        Assert.AreEqual(Cli.Success, added.ExitCode, added.Output + added.Error);
        string id = Team + "/" + name;
        PlaceInCache(repo, ShaOf(repo, id), content);
        return id;
    }

    private static void PlaceInCache(CorpusRepo repo, string sha256, byte[] content)
    {
        string path = CorpusCache.Of(repo.Layout).PathOf(sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    private static string ShaOf(CorpusRepo repo, string id)
    {
        using JsonDocument manifest = repo.ManifestJson(id[..id.IndexOf('/', StringComparison.Ordinal)]);
        return CorpusRepo.EntryOf(manifest, id).GetProperty("sha256").GetString()!;
    }
}
