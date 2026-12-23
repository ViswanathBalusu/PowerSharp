// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ole;
using OleBuilder = PowerSharp.Tests.Formats.Ole.PropertySetBuilder;
using PptBuilder = PowerSharp.Formats.Ppt.Writer.PropertySetBuilder;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="PptBuilder"/> (T22.18.04, FR-PPT-257 to FR-PPT-259, FR-PPT-336, SR-PPT-009, SR-PPT-010): every mapped property of the
/// summary, document summary and user-defined sections round-trips through <see cref="PropertySetMapper"/>, a Japanese title with a 1252
/// source switches the section to 1200 while 932 is kept, custom properties of every type are written with the layout of [MS-OLEPS], preserved
/// properties come back, the thumbnail is written on request, and the output is deterministic. The streams the tests read are written by the
/// independent <see cref="OleBuilder"/>; the expected values are literals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-336")]
[Requirement("FR-PPT-257")]
[Requirement("FR-PPT-258")]
[Requirement("FR-PPT-259")]
[Requirement("SR-PPT-009")]
[Requirement("SR-PPT-010")]
public sealed class PropertySetBuilderTests
{
    private static readonly Guid s_summary = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    private static readonly Guid s_documentSummary = new("D5CDD502-2E9C-101B-9397-08002B2CF9AE");
    private static readonly Guid s_userDefined = new("D5CDD505-2E9C-101B-9397-08002B2CF9AE");
    private static readonly string[] s_ps2224 = ["PS2224"];
    private static readonly string[] s_titles = ["Office Theme", "Intro", "Close"];
    private static readonly string[] s_threeSkips = ["PS2224", "PS2224", "PS2224"];
    private static readonly string[] s_twoSkips = ["PS2224", "PS2224"];
    private static readonly string[] s_duplicate = ["PS0714"];
    private static readonly string[] s_dropAndSkip = ["PS0102", "PS2224"];
    private static readonly string[] s_japaneseTitles = ["表紙", "終わり"];

    // 2024-01-01T00:00:00Z as a FILETIME: 116444736000000000 for 1970-01-01 plus 19723 days of 864000000000.
    private const long NewYear2024 = 133_485_408_000_000_000L;
    private const long Day = 864_000_000_000L;

    private static (PropertySetStreams Streams, CollectingDiagnosticsSink Sink) Build(
        DocumentProperties properties,
        int sourceCodePage = 1252,
        bool writeThumbnail = true,
        PropertySetThumbnail? thumbnail = null,
        PptLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        PropertySetStreams streams = PptBuilder.Build(properties, sourceCodePage, writeThumbnail, thumbnail, new DiagnosticsReporter(sink), limits);
        return (streams, sink);
    }

    private static (DocumentProperties Properties, PropertySetMapResult Result, CollectingDiagnosticsSink Sink) Map(PropertySetStreams streams)
    {
        return Map(streams.SummaryInformation, streams.DocumentSummaryInformation);
    }

    private static (DocumentProperties Properties, PropertySetMapResult Result, CollectingDiagnosticsSink Sink) Map(byte[]? summary, byte[]? documentSummary)
    {
        var properties = new DocumentProperties();
        var sink = new CollectingDiagnosticsSink();
        PropertySetMapResult result = PropertySetMapper.Map(summary ?? [], documentSummary ?? [], properties, new DiagnosticsReporter(sink));
        return (properties, result, sink);
    }

    private static OlePropertySetStream Read(byte[] bytes)
    {
        var sink = new CollectingDiagnosticsSink();
        OlePropertySetStream? stream = PropertySetReader.Read(bytes, "stream", new DiagnosticsReporter(sink), 10_000);
        Assert.IsNotNull(stream);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        return stream;
    }

    private static OleProperty Property(OlePropertySetStream stream, int section, uint id)
    {
        Assert.IsTrue(stream.Sections[section].TryGetProperty(id, out OleProperty property), "property " + id);
        return property;
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static List<PreservedPropertyEntry> Preserved(DocumentProperties properties)
    {
        var entries = new List<PreservedPropertyEntry>();
        foreach (PreservedPayload payload in properties.Preserved)
        {
            Assert.AreEqual(PropertySetMapper.PreservedRecordName, payload.LocalName);
            Assert.IsTrue(PropertySetMapper.TryDecodePreserved(payload.Data.Span, out PreservedPropertyEntry entry));
            entries.Add(entry);
        }

        return entries;
    }

    private static PreservedPropertyEntry PreservedById(DocumentProperties properties, Guid formatId, uint id)
    {
        return Preserved(properties).Single(e => e.FormatId == formatId && e.PropertyId == id);
    }

    // ---- Every mapped property ----

    [TestMethod]
    public void Build_RoundTripsEveryMappedProperty()
    {
        var source = new DocumentProperties();
        CoreProperties core = source.Core;
        ExtendedProperties extended = source.Extended;
        core.Title = "Quarterly plan";
        core.Subject = "Finance";
        core.Creator = "A. Author";
        core.Keywords = "plan; budget";
        core.Description = "A comment";
        core.LastModifiedBy = "B. Editor";
        core.Revision = "7";
        core.LastPrinted = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        core.Created = new DateTimeOffset(2024, 1, 2, 9, 0, 0, TimeSpan.FromHours(9));
        core.Modified = new DateTimeOffset(2024, 1, 3, 0, 0, 0, TimeSpan.Zero);
        core.Category = "Reports";
        core.ContentType = "Presentation";
        core.ContentStatus = "Final";
        core.Language = "en-US";
        extended.Template = "Blank.potx";
        extended.TotalEditingTime = TimeSpan.FromSeconds(60);
        extended.Words = 123;
        extended.Application = "PowerSharp";
        extended.DocSecurity = 1;
        extended.PresentationFormat = "On-screen Show (4:3)";
        extended.Paragraphs = 9;
        extended.Slides = 3;
        extended.Notes = 2;
        extended.HiddenSlides = 1;
        extended.MultimediaClips = 4;
        extended.ScaleCrop = true;
        extended.SetHeadingPairs([new HeadingPair("Theme", 1), new HeadingPair("Slide Titles", 2)]);
        extended.SetTitlesOfParts(s_titles);
        extended.Manager = "M. Manager";
        extended.Company = "Contoso";
        extended.LinksUpToDate = true;
        extended.SharedDoc = false;
        extended.HyperlinkBase = "https://example.com/base/";
        extended.HyperlinksChanged = true;
        extended.AppVersion = "16.0000";

        (PropertySetStreams streams, CollectingDiagnosticsSink buildSink) = Build(source);
        (DocumentProperties target, PropertySetMapResult result, CollectingDiagnosticsSink mapSink) = Map(streams);

        Assert.AreEqual(0, buildSink.Diagnostics.Count);
        Assert.AreEqual(0, mapSink.Diagnostics.Count);
        Assert.AreEqual(35, result.Mapped);
        Assert.AreEqual(0, result.Skipped);
        Assert.AreEqual(0, result.Preserved);
        Assert.AreEqual("Quarterly plan", target.Core.Title);
        Assert.AreEqual("Finance", target.Core.Subject);
        Assert.AreEqual("A. Author", target.Core.Creator);
        Assert.AreEqual("plan; budget", target.Core.Keywords);
        Assert.AreEqual("A comment", target.Core.Description);
        Assert.AreEqual("B. Editor", target.Core.LastModifiedBy);
        Assert.AreEqual("7", target.Core.Revision);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), target.Core.LastPrinted);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero), target.Core.Created);
        Assert.AreEqual(TimeSpan.Zero, target.Core.Created!.Value.Offset);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 3, 0, 0, 0, TimeSpan.Zero), target.Core.Modified);
        Assert.AreEqual("Reports", target.Core.Category);
        Assert.AreEqual("Presentation", target.Core.ContentType);
        Assert.AreEqual("Final", target.Core.ContentStatus);
        Assert.AreEqual("en-US", target.Core.Language);
        Assert.AreEqual("Blank.potx", target.Extended.Template);
        Assert.AreEqual(TimeSpan.FromSeconds(60), target.Extended.TotalEditingTime);
        Assert.AreEqual(123, target.Extended.Words);
        Assert.AreEqual("PowerSharp", target.Extended.Application);
        Assert.AreEqual(1, target.Extended.DocSecurity);
        Assert.AreEqual("On-screen Show (4:3)", target.Extended.PresentationFormat);
        Assert.AreEqual(9, target.Extended.Paragraphs);
        Assert.AreEqual(3, target.Extended.Slides);
        Assert.AreEqual(2, target.Extended.Notes);
        Assert.AreEqual(1, target.Extended.HiddenSlides);
        Assert.AreEqual(4, target.Extended.MultimediaClips);
        Assert.AreEqual(true, target.Extended.ScaleCrop);
        CollectionAssert.AreEqual(new[] { new HeadingPair("Theme", 1), new HeadingPair("Slide Titles", 2) }, target.Extended.HeadingPairs.ToArray());
        CollectionAssert.AreEqual(s_titles, target.Extended.TitlesOfParts.ToArray());
        Assert.AreEqual("M. Manager", target.Extended.Manager);
        Assert.AreEqual("Contoso", target.Extended.Company);
        Assert.AreEqual(true, target.Extended.LinksUpToDate);
        Assert.AreEqual(false, target.Extended.SharedDoc);
        Assert.AreEqual("https://example.com/base/", target.Extended.HyperlinkBase);
        Assert.AreEqual(true, target.Extended.HyperlinksChanged);
        Assert.AreEqual("16.0000", target.Extended.AppVersion);
        Assert.AreEqual(0, target.Custom.Count);
    }

    [TestMethod]
    public void Build_WritesTheIdentifiersOfTheStatisticsTheMapperPreserves()
    {
        var source = new DocumentProperties();
        source.Extended.Pages = 31;
        source.Extended.Characters = 5000;
        source.Extended.Lines = 77;
        source.Extended.CharactersWithSpaces = 6000;

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.AreEqual(31, Property(summary, 0, 0x0E).Value!.Integer);
        Assert.AreEqual(5000, Property(summary, 0, 0x10).Value!.Integer);
        Assert.AreEqual(77, Property(documentSummary, 0, 0x05).Value!.Integer);
        Assert.AreEqual(6000, Property(documentSummary, 0, 0x11).Value!.Integer);
        Assert.AreEqual(OleVarType.I4, Property(summary, 0, 0x0E).Value!.VarType);
    }

    [TestMethod]
    public void Build_MatchesTheIndependentBuilderByteForByte()
    {
        var source = new DocumentProperties();
        source.Core.Title = "Quarterly plan";
        source.Core.Creator = "A. Author";
        source.Core.Created = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero);
        source.Extended.Words = 123;
        source.Extended.Company = "Contoso";
        source.Extended.LinksUpToDate = true;
        source.Extended.Slides = 3;
        var summary = new OleBuilder();
        summary.AddSection(s_summary, 1252)
            .Add(2, Typed.LpStr("Quarterly plan"))
            .Add(4, Typed.LpStr("A. Author"))
            .Add(0xC, Typed.FileTime(NewYear2024 + Day))
            .Add(0xF, Typed.I4(123));
        var documentSummary = new OleBuilder();
        documentSummary.AddSection(s_documentSummary, 1252)
            .Add(7, Typed.I4(3))
            .Add(0xF, Typed.LpStr("Contoso"))
            .Add(0x10, Typed.Bool(false));

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source);

        CollectionAssert.AreEqual(summary.ToArray(), streams.SummaryInformation);
        CollectionAssert.AreEqual(documentSummary.ToArray(), streams.DocumentSummaryInformation);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Build_WritesBothStreamsForAPresentationWithoutProperties()
    {
        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(new DocumentProperties());

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.AreEqual(1, summary.Sections.Count);
        Assert.AreEqual(s_summary, summary.Sections[0].FormatId);
        Assert.AreEqual(0, summary.Sections[0].Properties.Count);
        Assert.AreEqual(1252, summary.Sections[0].CodePage);
        Assert.AreEqual(1, documentSummary.Sections.Count);
        Assert.AreEqual(s_documentSummary, documentSummary.Sections[0].FormatId);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Build_WritesTheVersionAsMajorAndMinorWords()
    {
        var source = new DocumentProperties();
        source.Extended.AppVersion = "12.0";
        source.Extended.LinksUpToDate = false;

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source);

        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.AreEqual(0x000C_0000, Property(documentSummary, 0, 0x17).Value!.Integer);
        Assert.AreEqual(OleValueKind.Boolean, Property(documentSummary, 0, 0x10).Value!.Kind);
        Assert.AreEqual(1, Property(documentSummary, 0, 0x10).Value!.Integer);
    }

    [TestMethod]
    public void Build_WritesTheEditingTimeAsADurationAndDatesAsUtc()
    {
        var source = new DocumentProperties();
        source.Extended.TotalEditingTime = TimeSpan.FromMinutes(3);
        source.Core.Modified = new DateTimeOffset(2024, 1, 2, 9, 0, 0, TimeSpan.FromHours(9));

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        Assert.AreEqual(1_800_000_000L, Property(summary, 0, 0x0A).Value!.Integer);
        Assert.AreEqual(NewYear2024 + Day, Property(summary, 0, 0x0D).Value!.Integer);
        Assert.AreEqual(OleValueKind.FileTime, Property(summary, 0, 0x0D).Value!.Kind);
    }

    [TestMethod]
    public void Build_SkipsValuesThatAPptCannotHoldWithPs2224()
    {
        var source = new DocumentProperties();
        source.Core.Title = "Kept";
        source.Core.Created = new DateTimeOffset(1500, 1, 1, 0, 0, 0, TimeSpan.Zero);
        source.Extended.TotalEditingTime = TimeSpan.FromSeconds(-5);
        source.Extended.AppVersion = "sixteen";

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.IsTrue(summary.Sections[0].Contains(2));
        Assert.IsFalse(summary.Sections[0].Contains(0x0C));
        Assert.IsFalse(summary.Sections[0].Contains(0x0A));
        Assert.IsFalse(documentSummary.Sections[0].Contains(0x17));
        CollectionAssert.AreEqual(s_threeSkips, Codes(sink));
    }

    // ---- The code page (FR-PPT-336) ----

    [TestMethod]
    public void Build_Keeps1252ForTextThatFitsIt()
    {
        var source = new DocumentProperties();
        source.Core.Title = "Café";

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source, 1252);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        Assert.AreEqual(1252, summary.Sections[0].CodePage);
        CollectionAssert.AreEqual(new byte[] { 0x1E, 0, 0, 0, 5, 0, 0, 0, 0x43, 0x61, 0x66, 0xE9, 0x00, 0x00, 0x00, 0x00 }, Property(summary, 0, 2).Raw.ToArray());
    }

    [TestMethod]
    public void Build_SwitchesToCodePage1200ForAJapaneseTitleWithA1252Source()
    {
        var source = new DocumentProperties();
        source.Core.Title = "日本語のタイトル";
        source.Core.Creator = "Ann";
        var expected = new OleBuilder();
        expected.AddSection(s_summary, 1200)
            .Add(2, Typed.LpWStr("日本語のタイトル"))
            .Add(4, Typed.LpWStr("Ann"));

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source, 1252);

        CollectionAssert.AreEqual(expected.ToArray(), streams.SummaryInformation);
        OlePropertySetStream summary = Read(streams.SummaryInformation);
        Assert.AreEqual(1200, summary.Sections[0].CodePage);
        Assert.AreEqual(OleVarType.LpWStr, Property(summary, 0, 2).Value!.VarType);
        (DocumentProperties target, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(streams);
        Assert.AreEqual("日本語のタイトル", target.Core.Title);
        Assert.AreEqual("Ann", target.Core.Creator);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Build_KeepsCodePage932ForAJapaneseTitleWithA932Source()
    {
        var source = new DocumentProperties();
        source.Core.Title = "日本";

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source, 932);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        Assert.AreEqual(932, summary.Sections[0].CodePage);

        // 0x93FA 0x967B is Shift JIS for 日本: a literal, not produced by an encoder.
        CollectionAssert.AreEqual(new byte[] { 0x1E, 0, 0, 0, 5, 0, 0, 0, 0x93, 0xFA, 0x96, 0x7B, 0x00, 0x00, 0x00, 0x00 }, Property(summary, 0, 2).Raw.ToArray());
        Assert.AreEqual("日本", Map(streams).Properties.Core.Title);
    }

    [TestMethod]
    public void Build_Uses1200ForASourceCodePageWithoutAnEncoding()
    {
        var source = new DocumentProperties();
        source.Core.Title = "abc";

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source, 31_337);

        Assert.AreEqual(1200, Read(streams.SummaryInformation).Sections[0].CodePage);
        Assert.AreEqual("abc", Map(streams).Properties.Core.Title);
    }

    [TestMethod]
    public void Build_ChoosesTheCodePageOfEverySectionOnItsOwn()
    {
        var source = new DocumentProperties();
        source.Core.Title = "日本語";
        source.Extended.Manager = "Müller";
        _ = source.Custom.Set("Prénom", PropertyValue.From("Zoë"));
        _ = source.Custom.Set("名前", PropertyValue.From("x"));

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source, 1252);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.AreEqual(1200, summary.Sections[0].CodePage);
        Assert.AreEqual(1252, documentSummary.Sections[0].CodePage);
        Assert.AreEqual(s_userDefined, documentSummary.Sections[1].FormatId);
        Assert.AreEqual(1200, documentSummary.Sections[1].CodePage);
        Assert.AreEqual("名前", documentSummary.Sections[1].Dictionary![3]);
        (DocumentProperties target, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(streams);
        Assert.AreEqual("日本語", target.Core.Title);
        Assert.AreEqual("Müller", target.Extended.Manager);
        Assert.IsTrue(target.Custom.TryGet("名前", out CustomProperty? japanese));
        Assert.IsTrue(japanese.Value.TryGet(out string? text));
        Assert.AreEqual("x", text);
    }

    [TestMethod]
    public void Build_WritesStringVectorsAsUnicodeInA1200Section()
    {
        var source = new DocumentProperties();
        source.Extended.SetHeadingPairs([new HeadingPair("スライド", 2)]);
        source.Extended.SetTitlesOfParts(["表紙", "終わり"]);

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source, 1252);

        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.AreEqual(1200, documentSummary.Sections[0].CodePage);
        Assert.AreEqual((ushort)(OleVarType.Vector | OleVarType.LpWStr), Property(documentSummary, 0, 0x0D).Value!.VarType);
        (DocumentProperties target, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(streams);
        CollectionAssert.AreEqual(new[] { new HeadingPair("スライド", 2) }, target.Extended.HeadingPairs.ToArray());
        CollectionAssert.AreEqual(s_japaneseTitles, target.Extended.TitlesOfParts.ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- Custom properties (FR-PPT-259) ----

    [TestMethod]
    public void Build_WritesCustomPropertiesOfEveryTypeWithTheirIdentifiersAndNames()
    {
        var source = new DocumentProperties();
        _ = source.Custom.Set("text", PropertyValue.From("Café"));
        _ = source.Custom.Set("int", PropertyValue.From(-7));
        _ = source.Custom.Set("double", PropertyValue.From(2.5));
        _ = source.Custom.Set("flag", PropertyValue.From(true));
        _ = source.Custom.Set("date", PropertyValue.From(new DateTimeOffset(2024, 1, 2, 9, 0, 0, TimeSpan.FromHours(9))));
        _ = source.Custom.Set("long", PropertyValue.From(1L << 40));
        _ = source.Custom.Set("uint", PropertyValue.From(4_000_000_000u));
        _ = source.Custom.Set("ulong", PropertyValue.From(ulong.MaxValue));
        _ = source.Custom.Set("single", PropertyValue.From(1.5f));
        _ = source.Custom.Set("decimal", PropertyValue.From(123.45m));
        _ = source.Custom.Set("negative", PropertyValue.From(-1.5m));
        _ = source.Custom.Set("currency", PropertyValue.FromCurrency(12.3456m));
        _ = source.Custom.Set("guid", PropertyValue.From(new Guid("00112233-4455-6677-8899-AABBCCDDEEFF")));
        _ = source.Custom.Set("blob", PropertyValue.From(new byte[] { 1, 2, 3 }));
        _ = source.Custom.Set("error", PropertyValue.FromError(0x8000_4005));

        (PropertySetStreams streams, CollectingDiagnosticsSink buildSink) = Build(source);
        (DocumentProperties target, PropertySetMapResult result, CollectingDiagnosticsSink mapSink) = Map(streams);

        Assert.AreEqual(0, buildSink.Diagnostics.Count);
        Assert.AreEqual(0, mapSink.Diagnostics.Count);

        // The five types the mapper knows come back as custom properties, with the identifiers they were written under.
        Assert.AreEqual(5, target.Custom.Count);
        Assert.AreEqual(10, result.Preserved);
        Assert.AreEqual(10, target.Preserved.Count);
        Assert.IsTrue(target.Custom["text"].Value.TryGet(out string? text));
        Assert.AreEqual("Café", text);
        Assert.IsTrue(target.Custom["int"].Value.TryGet(out int number));
        Assert.AreEqual(-7, number);
        Assert.IsTrue(target.Custom["double"].Value.TryGet(out double real));
        Assert.AreEqual(2.5, real);
        Assert.IsTrue(target.Custom["flag"].Value.TryGet(out bool flag));
        Assert.IsTrue(flag);
        Assert.IsTrue(target.Custom["date"].Value.TryGet(out DateTimeOffset date));
        Assert.AreEqual(new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero), date);
        Assert.AreEqual(TimeSpan.Zero, date.Offset);
        Assert.AreEqual(2, target.Custom["text"].Pid);
        Assert.AreEqual(3, target.Custom["int"].Pid);

        // The others are preserved by the mapper: the typed values are literals of [MS-OLEPS] section 2.15.
        AssertPreserved(target, 7, "long", [0x14, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0]);
        AssertPreserved(target, 8, "uint", [0x13, 0, 0, 0, 0x00, 0x28, 0x6B, 0xEE]);
        AssertPreserved(target, 9, "ulong", [0x15, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);
        AssertPreserved(target, 10, "single", [0x04, 0, 0, 0, 0x00, 0x00, 0xC0, 0x3F]);
        AssertPreserved(target, 11, "decimal", [0x0E, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0x39, 0x30, 0, 0, 0, 0, 0, 0]);
        AssertPreserved(target, 12, "negative", [0x0E, 0, 0, 0, 0, 0, 1, 0x80, 0, 0, 0, 0, 0x0F, 0, 0, 0, 0, 0, 0, 0]);
        AssertPreserved(target, 13, "currency", [0x06, 0, 0, 0, 0x40, 0xE2, 0x01, 0x00, 0, 0, 0, 0]);
        AssertPreserved(target, 14, "guid", [0x48, 0, 0, 0, 0x33, 0x22, 0x11, 0x00, 0x55, 0x44, 0x77, 0x66, 0x88, 0x99, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF]);
        AssertPreserved(target, 15, "blob", [0x41, 0, 0, 0, 3, 0, 0, 0, 1, 2, 3, 0]);
        AssertPreserved(target, 16, "error", [0x0A, 0, 0, 0, 0x05, 0x40, 0x00, 0x80]);
    }

    private static void AssertPreserved(DocumentProperties properties, uint id, string name, byte[] raw)
    {
        PreservedPropertyEntry entry = PreservedById(properties, s_userDefined, id);
        Assert.AreEqual(name, entry.Name);
        Assert.AreEqual(1252, entry.CodePage);
        CollectionAssert.AreEqual(raw, entry.Raw, name);
    }

    [TestMethod]
    public void Build_WritesTheUserDefinedSectionAsTheIndependentBuilderDoes()
    {
        var source = new DocumentProperties();
        _ = source.Custom.Set("Project", PropertyValue.From("Atlas"));
        _ = source.Custom.Set("Count", PropertyValue.From(42));
        var expected = new OleBuilder();
        expected.AddSection(s_documentSummary, 1252);
        expected.AddSection(s_userDefined, 1252)
            .Dictionary((2, "Project"), (3, "Count"))
            .Add(2, Typed.LpStr("Atlas"))
            .Add(3, Typed.I4(42));

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source);

        CollectionAssert.AreEqual(expected.ToArray(), streams.DocumentSummaryInformation);
    }

    [TestMethod]
    public void Build_KeepsTheIdentifiersOfLoadedCustomProperties()
    {
        var custom = new OleBuilder();
        custom.AddSection(s_documentSummary, 1252);
        custom.AddSection(s_userDefined, 1252)
            .Dictionary((5, "Five"), (9, "Nine"))
            .Add(5, Typed.LpStr("a"))
            .Add(9, Typed.I4(9));
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(null, custom.ToArray());

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(loaded);

        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        Assert.AreEqual("Five", documentSummary.Sections[1].Dictionary![5]);
        Assert.AreEqual("Nine", documentSummary.Sections[1].Dictionary![9]);
        Assert.AreEqual(9, Property(documentSummary, 1, 9).Value!.Integer);
    }

    [TestMethod]
    public void Build_GivesACustomPropertyANewIdentifierWhenAPreservedPropertyHasIt()
    {
        var file = new OleBuilder();
        file.AddSection(s_documentSummary, 1252);
        file.AddSection(s_userDefined, 1252)
            .Dictionary((2, "A"), (3, "B"), (4, "_PID_HLINKS"))
            .Add(2, Typed.LpStr("a"))
            .Add(3, Typed.LpStr("b"))
            .Add(4, Typed.Blob([1, 2, 3, 4]));
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(null, file.ToArray());

        // The collection chooses 4 for the new property: it does not know the preserved one.
        CustomProperty added = loaded.Custom.Set("Fresh", PropertyValue.From("new"));
        Assert.AreEqual(4, added.Pid);

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(loaded);

        OlePropertySetStream documentSummary = Read(streams.DocumentSummaryInformation);
        IReadOnlyDictionary<uint, string> names = documentSummary.Sections[1].Dictionary!;
        Assert.AreEqual("_PID_HLINKS", names[4]);
        Assert.AreEqual("Fresh", names[5]);
        Assert.AreEqual("new", Property(documentSummary, 1, 5).Value!.Text);
        CollectionAssert.AreEqual(new byte[] { 0x41, 0, 0, 0, 4, 0, 0, 0, 1, 2, 3, 4 }, Property(documentSummary, 1, 4).Raw.ToArray());
        (DocumentProperties again, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(streams);
        Assert.AreEqual(3, again.Custom.Count);
        Assert.AreEqual(5, again.Custom["Fresh"].Pid);
    }

    [TestMethod]
    public void Build_SkipsACustomValueOfRawXmlAndADateBefore1601WithPs2224()
    {
        var source = new DocumentProperties();
        _ = source.Custom.Set("raw", PropertyValue.FromRaw("<vt:i4>1</vt:i4>"));
        _ = source.Custom.Set("old", PropertyValue.From(new DateTimeOffset(1500, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        _ = source.Custom.Set("kept", PropertyValue.From(1));

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source);

        CollectionAssert.AreEqual(s_twoSkips, Codes(sink));
        (DocumentProperties target, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(streams);
        Assert.AreEqual(1, target.Custom.Count);
        Assert.IsTrue(target.Custom.Contains("kept"));
    }

    [TestMethod]
    public void Build_WritesTheValueOfALinkedCustomPropertyAndReportsTheLostLink()
    {
        var source = new DocumentProperties();
        CustomProperty property = source.Custom.Set("linked", PropertyValue.From("value"));
        property.LinkTarget = "Bookmark";

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source);

        CollectionAssert.AreEqual(s_ps2224, Codes(sink));
        Assert.IsTrue(Map(streams).Properties.Custom.Contains("linked"));
    }

    [TestMethod]
    public void Build_StopsWithAResourceLimitWhenTheSectionHasTooManyProperties()
    {
        var source = new DocumentProperties();
        for (int i = 0; i < 6; i++)
        {
            _ = source.Custom.Set("p" + i, PropertyValue.From(i));
        }

        PptLimits limits = PptLimits.Default with { MaxPropertiesPerPropertySet = 7 };
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Build(source, limits: limits));
        _ = Build(source, limits: PptLimits.Default with { MaxPropertiesPerPropertySet = 8 });
    }

    // ---- Preserved properties (FR-PPT-258) ----

    private static (byte[] Summary, byte[] DocumentSummary) FileWithPreservedProperties()
    {
        var summary = new OleBuilder();
        summary.AddSection(s_summary, 1252)
            .Add(2, Typed.LpStr("Kept title"))
            .Add(0xE, Typed.I4(31))
            .Add(0x11, Typed.Raw(0x47, 0x0C, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 8, 0, 0, 0, 1, 2, 3, 4))
            .Add(0x30, Typed.LpStr("Note"));
        var documentSummary = new OleBuilder();
        documentSummary.AddSection(s_documentSummary, 1252)
            .Add(4, Typed.I4(1234))
            .Add(0x18, Typed.Blob([7, 7, 7]));
        documentSummary.AddSection(s_userDefined, 1252)
            .Dictionary((2, "Name"), (3, "big"), (4, "NAME"), (5, "_PID_HLINKS"))
            .Add(2, Typed.LpStr("first"))
            .Add(3, Typed.Raw(0x14, 1, 2, 3, 4, 5, 6, 7, 8))
            .Add(4, Typed.LpStr("second"))
            .Add(5, Typed.Blob([9, 9]));
        return (summary.ToArray(), documentSummary.ToArray());
    }

    private static List<(Guid FormatId, uint Id, string? Name, string Raw)> Describe(DocumentProperties properties)
    {
        var list = new List<(Guid, uint, string?, string)>();
        foreach (PreservedPropertyEntry entry in Preserved(properties))
        {
            list.Add((entry.FormatId, entry.PropertyId, entry.Name, Convert.ToHexString(entry.Raw)));
        }

        list.Sort(static (a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : a.Item2.CompareTo(b.Item2));
        return list;
    }

    [TestMethod]
    public void Build_WritesPreservedPropertiesBackAndTheyMapAgainToTheSameContent()
    {
        (byte[] summary, byte[] documentSummary) = FileWithPreservedProperties();
        (DocumentProperties first, PropertySetMapResult firstResult, CollectingDiagnosticsSink _) = Map(summary, documentSummary);
        Assert.AreEqual(8, firstResult.Preserved);

        (PropertySetStreams streams, CollectingDiagnosticsSink buildSink) = Build(first, 1252);
        (DocumentProperties second, PropertySetMapResult secondResult, CollectingDiagnosticsSink mapSink) = Map(streams);

        Assert.AreEqual(0, buildSink.Diagnostics.Count);
        Assert.AreEqual(firstResult, secondResult);
        CollectionAssert.AreEqual(Describe(first), Describe(second));
        Assert.AreEqual("Kept title", second.Core.Title);
        Assert.AreEqual(1, second.Custom.Count);
        Assert.IsTrue(second.Custom.Contains("Name"));

        // The duplicate name is reported again, as the reader reports it.
        CollectionAssert.AreEqual(s_duplicate, Codes(mapSink));

        // The preserved bytes are written as they were: the output is byte-identical to the input apart from the order of the entries.
        OlePropertySetStream written = Read(streams.SummaryInformation);
        OlePropertySetStream original = Read(summary);
        foreach (uint id in new uint[] { 0xE, 0x11, 0x30 })
        {
            CollectionAssert.AreEqual(Property(original, 0, id).Raw.ToArray(), Property(written, 0, id).Raw.ToArray(), "property " + id);
        }
    }

    [TestMethod]
    public void Build_IsDeterministic()
    {
        (byte[] summary, byte[] documentSummary) = FileWithPreservedProperties();
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(summary, documentSummary);
        loaded.Core.Title = "日本";
        _ = loaded.Custom.Set("extra", PropertyValue.From(2.5));

        (PropertySetStreams one, CollectingDiagnosticsSink _) = Build(loaded);
        (PropertySetStreams two, CollectingDiagnosticsSink _) = Build(loaded);

        CollectionAssert.AreEqual(one.SummaryInformation, two.SummaryInformation);
        CollectionAssert.AreEqual(one.DocumentSummaryInformation, two.DocumentSummaryInformation);
    }

    [TestMethod]
    public void Build_TheModelWinsOverAPreservedPropertyOfTheSameIdentifier()
    {
        (byte[] summary, byte[] documentSummary) = FileWithPreservedProperties();
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(summary, documentSummary);
        loaded.Extended.Pages = 99;

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(loaded);

        OlePropertySetStream written = Read(streams.SummaryInformation);
        Assert.AreEqual(99, Property(written, 0, 0xE).Value!.Integer);
        Assert.AreEqual(1, written.Sections[0].Properties.Count(static p => p.Id == 0xE));
    }

    [TestMethod]
    public void Build_CopiesAPreservedStringOfTheSameCodePageByteForByte()
    {
        var file = new OleBuilder();
        file.AddSection(s_summary, 932)
            .Add(2, Typed.LpStr("日本", 932))
            .Add(0x20, Typed.LpStr("日本語", 932));
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(file.ToArray(), null);

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(loaded, 932);

        OlePropertySetStream written = Read(streams.SummaryInformation);
        Assert.AreEqual(932, written.Sections[0].CodePage);
        CollectionAssert.AreEqual(
            new byte[] { 0x1E, 0, 0, 0, 7, 0, 0, 0, 0x93, 0xFA, 0x96, 0x7B, 0x8C, 0xEA, 0x00, 0x00 },
            Property(written, 0, 0x20).Raw.ToArray());
    }

    [TestMethod]
    public void Build_WritesAPreservedStringAgainWhenTheCodePageOfTheSectionChanges()
    {
        var file = new OleBuilder();
        file.AddSection(s_summary, 932).Add(0x20, Typed.LpStr("日本語", 932));
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(file.ToArray(), null);

        // The source says 1252, which cannot hold the preserved text: the section moves to 1200 and the string to VT_LPWSTR.
        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(loaded, 1252);

        OlePropertySetStream written = Read(streams.SummaryInformation);
        Assert.AreEqual(1200, written.Sections[0].CodePage);
        Assert.AreEqual(OleVarType.LpWStr, Property(written, 0, 0x20).Value!.VarType);
        Assert.AreEqual("日本語", Property(written, 0, 0x20).Value!.Text);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Build_CarriesAPreservedStringVectorToAnotherCodePage()
    {
        var file = new OleBuilder();
        file.AddSection(s_summary, 1252).Add(0x21, Typed.VectorLpStr(["Zoë", "Ann"], 1252));
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(file.ToArray(), null);
        loaded.Core.Title = "日本";

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(loaded, 1252);

        OlePropertySetStream written = Read(streams.SummaryInformation);
        Assert.AreEqual(1200, written.Sections[0].CodePage);
        OleValue vector = Property(written, 0, 0x21).Value!;
        Assert.AreEqual((ushort)(OleVarType.Vector | OleVarType.LpWStr), vector.VarType);
        Assert.AreEqual("Zoë", vector.Items![0].Text);
        Assert.AreEqual("Ann", vector.Items![1].Text);
    }

    [TestMethod]
    public void Build_AValueTheReaderDoesNotInterpretIsWrittenAsItWasRead()
    {
        var file = new OleBuilder();
        file.AddSection(s_summary, 1252).Add(0x22, Typed.Raw(0x2003, 1, 2, 3, 4, 5, 6, 7, 8));
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(file.ToArray(), null);
        loaded.Core.Title = "日本";

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(loaded, 1252);

        OlePropertySetStream written = Read(streams.SummaryInformation);
        CollectionAssert.AreEqual(
            new byte[] { 0x03, 0x20, 0x00, 0x00, 1, 2, 3, 4, 5, 6, 7, 8 },
            Property(written, 0, 0x22).Raw.ToArray());
    }

    [TestMethod]
    public void Build_DropsPreservedPropertiesOfAFormatThatIsNotOneOfTheThree()
    {
        var source = new DocumentProperties();
        var formatId = new Guid("0F1E2D3C-4B5A-4978-8695-A4B3C2D1E0F0");
        byte[] entry = PropertySetMapper.EncodePreserved(formatId, 5, 1252, null, [0x03, 0x00, 0x00, 0x00, 1, 0, 0, 0]);
        source.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, PropertySetMapper.PreservedRecordName, entry));
        source.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, PropertySetMapper.PreservedRecordName, [1, 2, 3]));

        (PropertySetStreams streams, CollectingDiagnosticsSink sink) = Build(source);

        CollectionAssert.AreEqual(s_dropAndSkip, Codes(sink));
        StringAssert.EndsWith(sink.Diagnostics[0].Message, ": PropertySection 0f1e2d3c-4b5a-4978-8695-a4b3c2d1e0f0.");
        Assert.AreEqual(0, Read(streams.SummaryInformation).Sections[0].Properties.Count);
    }

    // ---- The thumbnail (FR-PPT-336) ----

    [TestMethod]
    public void Build_WritesTheThumbnailAsAClipboardValueWhenRequestedAndRendered()
    {
        var source = new DocumentProperties();
        var thumbnail = new PropertySetThumbnail(8, new byte[] { 0xAA, 0xBB, 0xCC });

        (PropertySetStreams streams, CollectingDiagnosticsSink _) = Build(source, thumbnail: thumbnail);

        OlePropertySetStream summary = Read(streams.SummaryInformation);
        OleProperty property = Property(summary, 0, 0x11);
        Assert.AreEqual(OleVarType.ClipboardFormat, property.Value!.VarType);

        // VT_CF: type, padding, the size (format word and data), 0xFFFFFFFF for a Windows format, the format 8 (CF_DIB), the data, padding.
        CollectionAssert.AreEqual(
            new byte[] { 0x47, 0, 0, 0, 0x0B, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0x08, 0, 0, 0, 0xAA, 0xBB, 0xCC, 0x00 },
            property.Raw.ToArray());
    }

    [TestMethod]
    public void Build_WritesNoThumbnailWithoutOneRenderedOrWhenNotRequested()
    {
        var source = new DocumentProperties();
        var thumbnail = new PropertySetThumbnail(8, new byte[] { 1 });

        (PropertySetStreams withoutService, CollectingDiagnosticsSink _) = Build(source, thumbnail: null);
        (PropertySetStreams notRequested, CollectingDiagnosticsSink _) = Build(source, writeThumbnail: false, thumbnail: thumbnail);
        (PropertySetStreams empty, CollectingDiagnosticsSink _) = Build(source, thumbnail: new PropertySetThumbnail(8, default));

        Assert.IsFalse(Read(withoutService.SummaryInformation).Sections[0].Contains(0x11));
        Assert.IsFalse(Read(notRequested.SummaryInformation).Sections[0].Contains(0x11));
        Assert.IsFalse(Read(empty.SummaryInformation).Sections[0].Contains(0x11));
    }

    [TestMethod]
    public void Build_KeepsAThumbnailTheFileHadUnlessTheOptionsSayNoOrANewOneIsRendered()
    {
        (byte[] summary, byte[] documentSummary) = FileWithPreservedProperties();
        (DocumentProperties loaded, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(summary, documentSummary);
        byte[] original = Property(Read(summary), 0, 0x11).Raw.ToArray();

        (PropertySetStreams kept, CollectingDiagnosticsSink _) = Build(loaded);
        (PropertySetStreams dropped, CollectingDiagnosticsSink _) = Build(loaded, writeThumbnail: false);
        (PropertySetStreams replaced, CollectingDiagnosticsSink _) = Build(loaded, thumbnail: new PropertySetThumbnail(3, new byte[] { 5, 6, 7, 8 }));

        CollectionAssert.AreEqual(original, Property(Read(kept.SummaryInformation), 0, 0x11).Raw.ToArray());
        Assert.IsFalse(Read(dropped.SummaryInformation).Sections[0].Contains(0x11));
        CollectionAssert.AreEqual(
            new byte[] { 0x47, 0, 0, 0, 0x0C, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0x03, 0, 0, 0, 5, 6, 7, 8 },
            Property(Read(replaced.SummaryInformation), 0, 0x11).Raw.ToArray());
    }

    // ---- Arguments ----

    [TestMethod]
    public void Build_RejectsNullArguments()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptBuilder.Build(null!, 1252, true, null, reporter));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptBuilder.Build(new DocumentProperties(), 1252, true, null, null!));
    }
}
