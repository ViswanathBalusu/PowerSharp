// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;
using CustomDataNode = PowerSharp.CustomData;

namespace PowerSharp.Tests.Importing;

/// <summary>
/// Tests of the provenance tags (T31.01.02, FR-IMP-007, FR-IMP-504): writing, reading and removing the <c>PowerSharp.Import.*</c> tags on
/// slides, that nothing is written when provenance is off, that stale tags of an earlier import go, that damaged tags are not trusted, and
/// that no path, user name or URI can be stored.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-007")]
[Requirement("FR-IMP-504")]
public sealed class ProvenanceTagsTests
{
    // SHA-256 of the ASCII text "abc" (FIPS 180-4 appendix B.1), written out so that the test does not use the code under test.
    private const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static readonly string[] s_stringMembers = ["Chart", "ImporterVersion", "Range", "SourceSha256"];

    private static readonly Guid s_seed = new("5b1e9d70-c3a4-4f68-9d2e-0a47b8c6e153");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide NewSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static string[] Names(CustomDataNode data)
    {
        return [.. data.Tags.Select(static t => t.Name)];
    }

    private static void AssertNames(CustomDataNode data, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Names(data));
    }

    // ---- Writing ----

    [TestMethod]
    public void Write_PdfPage_WritesTheDocumentedTagsInOrder()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = NewSlide(presentation).CustomData;
        var provenance = new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1.2.3", page: 7);

        bool written = ProvenanceTags.Write(data, provenance, recordProvenance: true);

        Assert.IsTrue(written);
        AssertNames(data, "PowerSharp.Import.Kind", "PowerSharp.Import.Source", "PowerSharp.Import.Page", "PowerSharp.Import.ImporterVersion");
        Assert.AreEqual("pdf", data.Tags["PowerSharp.Import.Kind"]);
        Assert.AreEqual(AbcHash, data.Tags["PowerSharp.Import.Source"]);
        Assert.AreEqual("7", data.Tags["PowerSharp.Import.Page"]);
        Assert.AreEqual("1.2.3", data.Tags["PowerSharp.Import.ImporterVersion"]);
    }

    [TestMethod]
    public void Write_WorkbookRangeAndChart_WritesThem()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;

        _ = ProvenanceTags.Write(
            data,
            new ImportProvenance(ImportSourceKind.Workbook, AbcHash, "0.1.0", range: "Sheet1!A1:D10", chart: "Chart 3"),
            recordProvenance: true);

        AssertNames(
            data,
            "PowerSharp.Import.Kind",
            "PowerSharp.Import.Source",
            "PowerSharp.Import.Range",
            "PowerSharp.Import.Chart",
            "PowerSharp.Import.ImporterVersion");
        Assert.AreEqual("workbook", data.Tags["PowerSharp.Import.Kind"]);
        Assert.AreEqual("Sheet1!A1:D10", data.Tags["PowerSharp.Import.Range"]);
        Assert.AreEqual("Chart 3", data.Tags["PowerSharp.Import.Chart"]);
    }

    [TestMethod]
    [DataRow(ImportSourceKind.Pdf, "pdf")]
    [DataRow(ImportSourceKind.Html, "html")]
    [DataRow(ImportSourceKind.Workbook, "workbook")]
    [DataRow(ImportSourceKind.Csv, "csv")]
    public void Write_KindTokens_AreTheTokensOfTheImportReport(ImportSourceKind kind, string token)
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;

        _ = ProvenanceTags.Write(data, new ImportProvenance(kind, AbcHash, "1"), recordProvenance: true);

        Assert.AreEqual(token, data.Tags["PowerSharp.Import.Kind"]);
        Assert.IsTrue(ProvenanceTags.TryRead(data, out ImportProvenance? read));
        Assert.AreEqual(kind, read.Kind);
    }

    [TestMethod]
    public void Write_ProvenanceOff_WritesNothingAndRecordsNoChange()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = NewSlide(presentation).CustomData;
        long version = presentation.Version;

        bool written = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", page: 1), recordProvenance: false);

        Assert.IsFalse(written);
        Assert.IsEmpty(data.Tags);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(ProvenanceTags.HasAny(data));
    }

    [TestMethod]
    public void Write_ProvenanceOff_LeavesEarlierTagsAlone()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", page: 4), recordProvenance: true);

        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Html, AbcHash, "2"), recordProvenance: false);

        Assert.AreEqual("pdf", data.Tags["PowerSharp.Import.Kind"]);
        Assert.AreEqual("4", data.Tags["PowerSharp.Import.Page"]);
    }

    [TestMethod]
    public void Write_Again_RemovesTagsThatTheNewProvenanceDoesNotSet()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Workbook, AbcHash, "1", page: 2, range: "A1:B2", chart: "c"), true);

        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Html, AbcHash, "2"), true);

        AssertNames(data, "PowerSharp.Import.Kind", "PowerSharp.Import.Source", "PowerSharp.Import.ImporterVersion");
        Assert.AreEqual("html", data.Tags["PowerSharp.Import.Kind"]);
        Assert.AreEqual("2", data.Tags["PowerSharp.Import.ImporterVersion"]);
    }

    [TestMethod]
    public void Write_TheSameProvenanceTwice_RecordsNoSecondChange()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = NewSlide(presentation).CustomData;
        var provenance = new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", page: 3);
        _ = ProvenanceTags.Write(data, provenance, true);
        long version = presentation.Version;

        _ = ProvenanceTags.Write(data, provenance, true);

        Assert.AreEqual(version, presentation.Version);
        Assert.HasCount(4, data.Tags);
    }

    [TestMethod]
    public void Write_KeepsOtherTagsAndTheirOrder()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        data.Tags["Owner"] = "Ada";

        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Html, AbcHash, "1"), true);
        data.Tags["Stage"] = "draft";

        AssertNames(data, "Owner", "PowerSharp.Import.Kind", "PowerSharp.Import.Source", "PowerSharp.Import.ImporterVersion", "Stage");
    }

    // ---- Reading ----

    [TestMethod]
    public void TryRead_RoundTripsEveryField()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        var written = new ImportProvenance(ImportSourceKind.Workbook, AbcHash, "3.1.4-rc.1+b5", page: 12, range: "Data!B2:F40", chart: "Revenue");
        _ = ProvenanceTags.Write(data, written, true);

        Assert.IsTrue(ProvenanceTags.TryRead(data, out ImportProvenance? read));

        Assert.AreEqual(written, read);
        Assert.AreEqual(ImportSourceKind.Workbook, read.Kind);
        Assert.AreEqual(AbcHash, read.SourceSha256);
        Assert.AreEqual(12, read.Page);
        Assert.AreEqual("Data!B2:F40", read.Range);
        Assert.AreEqual("Revenue", read.Chart);
        Assert.AreEqual("3.1.4-rc.1+b5", read.ImporterVersion);
    }

    [TestMethod]
    public void TryRead_OwnerWithoutTags_ReturnsFalse()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;

        Assert.IsFalse(ProvenanceTags.TryRead(data, out ImportProvenance? read));
        Assert.IsNull(read);
    }

    [TestMethod]
    public void TryRead_NamesCompareIgnoringCase_AndUpperCaseHashIsNormalized()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        data.Tags["powersharp.import.kind"] = "pdf";
        data.Tags["POWERSHARP.IMPORT.SOURCE"] = AbcHash.ToUpperInvariant();
        data.Tags["PowerSharp.Import.ImporterVersion"] = "1";

        Assert.IsTrue(ProvenanceTags.TryRead(data, out ImportProvenance? read));
        Assert.AreEqual(AbcHash, read.SourceSha256);
    }

    [TestMethod]
    [DataRow("Kind", null)]
    [DataRow("Kind", "PDF")]
    [DataRow("Kind", "excel")]
    [DataRow("Kind", "")]
    [DataRow("Source", null)]
    [DataRow("Source", "")]
    [DataRow("Source", "ba7816bf")]
    [DataRow("Source", "zz7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [DataRow("Source", "C:\\Users\\ada\\deck.pdf")]
    [DataRow("ImporterVersion", null)]
    [DataRow("ImporterVersion", "")]
    [DataRow("ImporterVersion", "C:\\tools\\importer")]
    public void TryRead_DamagedRequiredTag_MeansNoProvenance(string name, string? value)
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", page: 1), true);
        if (value is null)
        {
            Assert.IsTrue(data.Tags.Remove("PowerSharp.Import." + name));
        }
        else
        {
            data.Tags["PowerSharp.Import." + name] = value;
        }

        Assert.IsFalse(ProvenanceTags.TryRead(data, out ImportProvenance? read));
        Assert.IsNull(read);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-3")]
    [DataRow("two")]
    [DataRow("")]
    [DataRow("99999999999")]
    [DataRow("+4")]
    [DataRow("4 ")]
    public void TryRead_DamagedPage_IsReadAsAbsent(string page)
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1"), true);
        data.Tags["PowerSharp.Import.Page"] = page;

        Assert.IsTrue(ProvenanceTags.TryRead(data, out ImportProvenance? read));
        Assert.IsNull(read.Page);
    }

    [TestMethod]
    [DataRow("C:\\Users\\ada\\book.xlsx")]
    [DataRow("/home/ada/book.xlsx")]
    [DataRow("https://ada:secret@example.com/b.xlsx")]
    [DataRow("")]
    public void TryRead_RangeAndChartHoldingAPathOrUri_AreReadAsAbsent(string text)
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Workbook, AbcHash, "1"), true);
        data.Tags["PowerSharp.Import.Range"] = text;
        data.Tags["PowerSharp.Import.Chart"] = text;

        Assert.IsTrue(ProvenanceTags.TryRead(data, out ImportProvenance? read));
        Assert.IsNull(read.Range);
        Assert.IsNull(read.Chart);
    }

    // ---- Removing ----

    [TestMethod]
    public void Remove_DropsOnlyTheProvenanceTagsAndKeepsTheOrderOfTheOthers()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        data.Tags["A"] = "1";
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", page: 2), true);
        data.Tags["B"] = "2";
        data.Tags["powersharp.import.Future"] = "x";
        data.Tags["PowerSharp.Imported"] = "kept, not under the prefix";

        int removed = ProvenanceTags.Remove(data);

        Assert.AreEqual(5, removed);
        AssertNames(data, "A", "B", "PowerSharp.Imported");
        Assert.IsFalse(ProvenanceTags.HasAny(data));
        Assert.IsFalse(ProvenanceTags.TryRead(data, out _));
    }

    [TestMethod]
    public void Remove_WithoutProvenance_ReturnsZeroAndRecordsNoChange()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = NewSlide(presentation).CustomData;
        data.Tags["A"] = "1";
        long version = presentation.Version;

        Assert.AreEqual(0, ProvenanceTags.Remove(data));

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Remove_LeavesAnEmptyCollection_SoNothingIsWritten()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        _ = ProvenanceTags.Write(data, new ImportProvenance(ImportSourceKind.Html, AbcHash, "1"), true);

        _ = ProvenanceTags.Remove(data);

        Assert.IsEmpty(data.Tags);
    }

    [TestMethod]
    public void HasAny_SeesAnyTagUnderThePrefix()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        data.Tags["Other"] = "1";
        Assert.IsFalse(ProvenanceTags.HasAny(data));

        data.Tags["PowerSharp.Import.Whatever"] = "1";

        Assert.IsTrue(ProvenanceTags.HasAny(data));
        Assert.IsFalse(ProvenanceTags.TryRead(data, out _));
    }

    // ---- No path, user name or URI (FR-IMP-504) ----

    [TestMethod]
    public void FromSource_StoresOnlyTheHashNotThePathOrTheUserName()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("secret-quarterly-deck.pdf", Encoding.ASCII.GetBytes("abc"));
        using var store = new BlobStore();
        var source = ImportSource.FromPath(path, store);
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;

        _ = ProvenanceTags.Write(data, ImportProvenance.FromSource(ImportSourceKind.Pdf, source, "1.0", page: 1), true);

        Assert.AreEqual(AbcHash, data.Tags["PowerSharp.Import.Source"]);
        string everything = string.Join('\n', data.Tags.Select(static t => t.Name + "=" + t.Value));
        Assert.DoesNotContain("secret-quarterly-deck", everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(directory.Path, everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("/", everything, StringComparison.Ordinal);
        Assert.HasCount(4, data.Tags);
    }

    [TestMethod]
    [DataRow("C:\\Users\\ada\\deck.pdf")]
    [DataRow("/home/ada/deck.pdf")]
    [DataRow("deck.pdf")]
    [DataRow("file:///C:/Users/ada/deck.pdf")]
    [DataRow("")]
    [DataRow("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad0")]
    [DataRow("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a")]
    public void Constructor_SourceThatIsNotAHash_Throws(string source)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ImportProvenance(ImportSourceKind.Pdf, source, "1"));
    }

    [TestMethod]
    [DataRow("C:\\Users\\ada\\book.xlsx")]
    [DataRow("\\\\server\\share\\book.xlsx")]
    [DataRow("/home/ada/book.xlsx")]
    [DataRow("https://ada:secret@example.com/b.xlsx")]
    [DataRow("ada@example.com://x")]
    [DataRow("")]
    [DataRow("Sheet\n1")]
    public void Constructor_RangeOrChartThatCouldBeAPathOrUri_Throws(string text)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ImportProvenance(ImportSourceKind.Workbook, AbcHash, "1", range: text));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ImportProvenance(ImportSourceKind.Workbook, AbcHash, "1", chart: text));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1 2")]
    [DataRow("C:\\tools")]
    [DataRow("ada@host")]
    [DataRow("v/1")]
    public void Constructor_VersionWithOtherCharacters_Throws(string version)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ImportProvenance(ImportSourceKind.Pdf, AbcHash, version));
    }

    [TestMethod]
    public void Constructor_InvalidArguments_ThrowTheDocumentedExceptions()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ImportProvenance(ImportSourceKind.Pdf, null!, "1"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ImportProvenance(ImportSourceKind.Pdf, AbcHash, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImportProvenance((ImportSourceKind)99, AbcHash, "1"));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", page: 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ImportProvenance(ImportSourceKind.Pdf, AbcHash, new string('1', 65)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", range: new string('A', 256)));
        Assert.AreEqual(255, new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1", range: new string('A', 255)).Range!.Length);
    }

    [TestMethod]
    public void Helpers_NullArguments_Throw()
    {
        CustomDataNode data = NewSlide(NewPresentation()).CustomData;
        var provenance = new ImportProvenance(ImportSourceKind.Pdf, AbcHash, "1");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ProvenanceTags.Write(null!, provenance, true));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ProvenanceTags.Write(data, null!, true));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ProvenanceTags.TryRead(null!, out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ProvenanceTags.HasAny(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ProvenanceTags.Remove(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ImportProvenance.FromSource(ImportSourceKind.Pdf, null!, "1"));
    }

    [TestMethod]
    public void ImportProvenance_HasNoMemberThatCouldHoldAPathAndIsImmutable()
    {
        // The only free texts are the range, the chart and the version, which the constructor checks; the members cannot be set afterwards.
        string[] stringMembers = [.. typeof(ImportProvenance)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(static p => p.PropertyType == typeof(string))
            .Select(static p => p.Name)
            .Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(s_stringMembers, stringMembers);
        foreach (PropertyInfo property in typeof(ImportProvenance).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.Name == "EqualityContract")
            {
                continue;
            }

            Assert.IsNull(property.SetMethod, property.Name + " must have no setter or init accessor.");
        }
    }
}
