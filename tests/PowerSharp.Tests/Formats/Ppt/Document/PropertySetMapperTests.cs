// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ole;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Tests of <see cref="PropertySetMapper"/> (T22.03.05, FR-PPT-257 to FR-PPT-261, SR-PPT-010): every identifier of the summary and the
/// document summary section maps to its core or extended property, the user-defined section maps to custom properties, <c>_PID_LINKBASE</c>
/// maps to the hyperlink base, an invalid entry is skipped with PS2224, and <c>MSIP_Label_*</c> properties pass through untouched. The
/// streams are written by <see cref="PropertySetBuilder"/>; the expected values are literals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-257")]
[Requirement("FR-PPT-258")]
[Requirement("FR-PPT-259")]
[Requirement("FR-PPT-260")]
[Requirement("FR-PPT-261")]
[Requirement("SR-PPT-010")]
public sealed class PropertySetMapperTests
{
    private static readonly string[] s_ps2224 = ["PS2224"];
    private static readonly string[] s_ps0714 = ["PS0714"];
    private static readonly string[] s_titles = ["Office Theme", "Intro", "Close"];
    private static readonly Guid s_summary = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    private static readonly Guid s_documentSummary = new("D5CDD502-2E9C-101B-9397-08002B2CF9AE");
    private static readonly Guid s_userDefined = new("D5CDD505-2E9C-101B-9397-08002B2CF9AE");

    // 2024-01-01T00:00:00Z as a FILETIME: 116444736000000000 for 1970-01-01 plus 19723 days of 864000000000.
    private const long NewYear2024 = 133_485_408_000_000_000L;

    private static (DocumentProperties Properties, PropertySetMapResult Result, CollectingDiagnosticsSink Sink) Map(byte[]? summary, byte[]? documentSummary)
    {
        var properties = new DocumentProperties();
        var sink = new CollectingDiagnosticsSink();
        PropertySetMapResult result = PropertySetMapper.Map(
            summary ?? [],
            documentSummary ?? [],
            properties,
            new DiagnosticsReporter(sink));
        return (properties, result, sink);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    // ---- Summary information ----

    [TestMethod]
    public void Map_SummaryInformation_MapsEveryIdentifier()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1252)
            .Add(2, Typed.LpStr("Quarterly plan"))
            .Add(3, Typed.LpStr("Finance"))
            .Add(4, Typed.LpStr("A. Author"))
            .Add(5, Typed.LpStr("plan; budget"))
            .Add(6, Typed.LpStr("A comment"))
            .Add(7, Typed.LpStr("Blank.potx"))
            .Add(8, Typed.LpStr("B. Editor"))
            .Add(9, Typed.LpStr("7"))
            .Add(0xA, Typed.FileTime(600_000_000))
            .Add(0xB, Typed.FileTime(NewYear2024))
            .Add(0xC, Typed.FileTime(NewYear2024 + 864_000_000_000))
            .Add(0xD, Typed.FileTime(NewYear2024 + (2 * 864_000_000_000)))
            .Add(0xF, Typed.I4(123))
            .Add(0x12, Typed.LpStr("Microsoft Office PowerPoint"))
            .Add(0x13, Typed.I4(1));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(builder.ToArray(), null);

        Assert.AreEqual("Quarterly plan", properties.Core.Title);
        Assert.AreEqual("Finance", properties.Core.Subject);
        Assert.AreEqual("A. Author", properties.Core.Creator);
        Assert.AreEqual("plan; budget", properties.Core.Keywords);
        Assert.AreEqual("A comment", properties.Core.Description);
        Assert.AreEqual("Blank.potx", properties.Extended.Template);
        Assert.AreEqual("B. Editor", properties.Core.LastModifiedBy);
        Assert.AreEqual("7", properties.Core.Revision);
        Assert.AreEqual(TimeSpan.FromSeconds(60), properties.Extended.TotalEditingTime);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), properties.Core.LastPrinted);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero), properties.Core.Created);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 3, 0, 0, 0, TimeSpan.Zero), properties.Core.Modified);
        Assert.AreEqual(TimeSpan.Zero, properties.Core.Created!.Value.Offset);
        Assert.AreEqual(123, properties.Extended.Words);
        Assert.AreEqual("Microsoft Office PowerPoint", properties.Extended.Application);
        Assert.AreEqual(1, properties.Extended.DocSecurity);
        Assert.AreEqual(15, result.Mapped);
        Assert.AreEqual(0, result.Skipped);
        Assert.AreEqual(0, Codes(sink).Length);
    }

    [TestMethod]
    public void Map_SummaryInformation_PreservesTheIdentifiersWithoutAModelProperty()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1252)
            .Add(2, Typed.LpStr("T"))
            .Add(0xE, Typed.I4(31))
            .Add(0x10, Typed.I4(5000))
            .Add(0x11, Typed.Blob([1, 2, 3]));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink _) = Map(builder.ToArray(), null);

        Assert.AreEqual(3, result.Preserved);
        Assert.AreEqual(3, properties.Preserved.Count);
        var entries = new List<PreservedPropertyEntry>();
        foreach (PreservedPayload payload in properties.Preserved)
        {
            Assert.AreEqual(PropertySetMapper.PreservedRecordName, payload.LocalName);
            Assert.IsTrue(PropertySetMapper.TryDecodePreserved(payload.Data.Span, out PreservedPropertyEntry entry));
            entries.Add(entry);
        }

        CollectionAssert.AreEqual(new uint[] { 0xE, 0x10, 0x11 }, entries.Select(static e => e.PropertyId).ToArray());
        Assert.AreEqual(s_summary, entries[0].FormatId);
        CollectionAssert.AreEqual(Typed.I4(31), entries[0].Raw);
        // The raw bytes run to the next property, so they carry the padding of the section to 4 bytes.
        CollectionAssert.AreEqual(Typed.Padded(Typed.Blob([1, 2, 3])), entries[2].Raw);
    }

    [TestMethod]
    public void Map_SummaryInformation_DecodesJapaneseTextWithCodePage932()
    {
        byte[] shiftJis = [0x93, 0xFA, 0x96, 0x7B, 0x00];
        byte[] typed = [0x1E, 0, 0, 0, (byte)shiftJis.Length, 0, 0, 0, .. shiftJis];
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 932).Add(2, typed);

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(builder.ToArray(), null);

        Assert.AreEqual("日本", properties.Core.Title);
    }

    [TestMethod]
    public void Map_SummaryInformation_DecodesUnicodeSectionsWithCodePage1200()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1200).Add(2, Typed.LpStr("Привет", 1200)).Add(4, Typed.LpWStr("Ünï"));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(builder.ToArray(), null);

        Assert.AreEqual("Привет", properties.Core.Title);
        Assert.AreEqual("Ünï", properties.Core.Creator);
    }

    [TestMethod]
    public void Map_SummaryInformation_SkipsATextPropertyOfTheWrongType()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1252).Add(2, Typed.I4(5)).Add(3, Typed.LpStr("kept"));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(builder.ToArray(), null);

        Assert.IsNull(properties.Core.Title);
        Assert.AreEqual("kept", properties.Core.Subject);
        Assert.AreEqual(1, result.Skipped);
        CollectionAssert.AreEqual(s_ps2224, Codes(sink));
    }

    [TestMethod]
    public void Map_SummaryInformation_TakesAZeroFileTimeAsNotSet()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1252).Add(0xB, Typed.FileTime(0)).Add(0xC, Typed.FileTime(NewYear2024));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink sink) = Map(builder.ToArray(), null);

        Assert.IsNull(properties.Core.LastPrinted);
        Assert.AreEqual(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), properties.Core.Created);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- Document summary information ----

    [TestMethod]
    public void Map_DocumentSummaryInformation_MapsEveryIdentifier()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_documentSummary, 1252)
            .Add(2, Typed.LpStr("Reports"))
            .Add(3, Typed.LpStr("On-screen Show (4:3)"))
            .Add(6, Typed.I4(40))
            .Add(7, Typed.I4(12))
            .Add(8, Typed.I4(3))
            .Add(9, Typed.I4(1))
            .Add(0xA, Typed.I4(2))
            .Add(0xB, Typed.Bool(false))
            .Add(0xC, Typed.VectorVariant(Typed.LpStr("Theme"), Typed.I4(1), Typed.LpStr("Slide Titles"), Typed.I4(2)))
            .Add(0xD, Typed.VectorLpStr(["Office Theme", "Intro", "Close"]))
            .Add(0xE, Typed.LpStr("The Manager"))
            .Add(0xF, Typed.LpStr("Contoso"))
            .Add(0x10, Typed.Bool(true))
            .Add(0x13, Typed.Bool(true))
            .Add(0x14, Typed.LpStr("https://example.test/base/"))
            .Add(0x16, Typed.Bool(true))
            .Add(0x17, Typed.I4(0x00100000))
            .Add(0x1A, Typed.LpStr("Presentation"))
            .Add(0x1B, Typed.LpStr("Draft"))
            .Add(0x1C, Typed.LpStr("en-US"));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(null, builder.ToArray());

        Assert.AreEqual("Reports", properties.Core.Category);
        Assert.AreEqual("On-screen Show (4:3)", properties.Extended.PresentationFormat);
        Assert.AreEqual(40, properties.Extended.Paragraphs);
        Assert.AreEqual(12, properties.Extended.Slides);
        Assert.AreEqual(3, properties.Extended.Notes);
        Assert.AreEqual(1, properties.Extended.HiddenSlides);
        Assert.AreEqual(2, properties.Extended.MultimediaClips);
        Assert.AreEqual(false, properties.Extended.ScaleCrop);
        Assert.AreEqual(2, properties.Extended.HeadingPairs.Count);
        Assert.AreEqual(new HeadingPair("Theme", 1), properties.Extended.HeadingPairs[0]);
        Assert.AreEqual(new HeadingPair("Slide Titles", 2), properties.Extended.HeadingPairs[1]);
        CollectionAssert.AreEqual(s_titles, properties.Extended.TitlesOfParts.ToArray());
        Assert.AreEqual("The Manager", properties.Extended.Manager);
        Assert.AreEqual("Contoso", properties.Extended.Company);
        Assert.AreEqual(false, properties.Extended.LinksUpToDate, "PIDDSI_LINKSDIRTY true means the links are not up to date.");
        Assert.AreEqual(true, properties.Extended.SharedDoc);
        Assert.AreEqual("https://example.test/base/", properties.Extended.HyperlinkBase);
        Assert.AreEqual(true, properties.Extended.HyperlinksChanged);
        Assert.AreEqual("16.0000", properties.Extended.AppVersion);
        Assert.AreEqual("Presentation", properties.Core.ContentType);
        Assert.AreEqual("Draft", properties.Core.ContentStatus);
        Assert.AreEqual("en-US", properties.Core.Language);
        Assert.AreEqual(0, result.Skipped);
        Assert.AreEqual(0, result.Preserved);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Map_DocumentSummaryInformation_FormatsTheApplicationVersionAsMajorAndFourDigitMinor()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_documentSummary, 1252).Add(0x17, Typed.I4(0x000C0000 | 5));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(null, builder.ToArray());

        Assert.AreEqual("12.0005", properties.Extended.AppVersion);
    }

    [TestMethod]
    public void Map_DocumentSummaryInformation_PreservesTheIdentifiersWithoutAModelProperty()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_documentSummary, 1252)
            .Add(4, Typed.I4(100))
            .Add(5, Typed.I4(20))
            .Add(0x11, Typed.I4(900))
            .Add(0x15, Typed.Blob([9, 9]))
            .Add(0x18, Typed.Blob([8]))
            .Add(0x1D, Typed.I4(3));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink _) = Map(null, builder.ToArray());

        Assert.AreEqual(6, result.Preserved);
        Assert.AreEqual(6, properties.Preserved.Count);
    }

    [TestMethod]
    public void Map_DocumentSummaryInformation_SkipsAHeadingPairWithoutACount()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_documentSummary, 1252)
            .Add(0xC, Typed.VectorVariant(Typed.LpStr("Theme"), Typed.LpStr("one")))
            .Add(7, Typed.I4(4));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(null, builder.ToArray());

        Assert.AreEqual(0, properties.Extended.HeadingPairs.Count);
        Assert.AreEqual(4, properties.Extended.Slides);
        Assert.AreEqual(1, result.Skipped);
        CollectionAssert.AreEqual(s_ps2224, Codes(sink));
    }

    // ---- User-defined properties ----

    [TestMethod]
    public void Map_UserDefined_MapsNamedPropertiesToCustomProperties()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "Project"), (3, "Revision"), (4, "Ratio"), (5, "Approved"), (6, "Due"));
        section.Add(2, Typed.LpStr("Atlas"))
            .Add(3, Typed.I4(-12))
            .Add(4, Typed.R8(0.25))
            .Add(5, Typed.Bool(true))
            .Add(6, Typed.FileTime(NewYear2024));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(null, builder.ToArray());

        Assert.AreEqual(5, properties.Custom.Count);
        Assert.IsTrue(properties.Custom["Project"].Value.TryGet(out string? text));
        Assert.AreEqual("Atlas", text);
        Assert.IsTrue(properties.Custom["Revision"].Value.TryGet(out int number));
        Assert.AreEqual(-12, number);
        Assert.IsTrue(properties.Custom["Ratio"].Value.TryGet(out double real));
        Assert.AreEqual(0.25, real);
        Assert.IsTrue(properties.Custom["Approved"].Value.TryGet(out bool flag));
        Assert.IsTrue(flag);
        Assert.IsTrue(properties.Custom["Due"].Value.TryGet(out DateTimeOffset due));
        Assert.AreEqual(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), due);
        Assert.AreEqual(2, properties.Custom["Project"].Pid);
        Assert.AreEqual(6, properties.Custom["Due"].Pid);
        Assert.AreEqual(5, result.Mapped);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Map_UserDefined_DecodesNamesWithTheCodePageOfTheSection()
    {
        byte[] name = [0x93, 0xFA, 0x96, 0x7B, 0x00];
        var dictionary = new List<byte>();
        dictionary.AddRange(Typed.U32(1));
        dictionary.AddRange(Typed.U32(2));
        dictionary.AddRange(Typed.U32((uint)name.Length));
        dictionary.AddRange(name);
        var builder = new PropertySetBuilder();
        builder.AddSection(s_userDefined, 932).Add(0, [.. dictionary]).Add(2, Typed.I4(1));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(null, builder.ToArray());

        Assert.IsTrue(properties.Custom.Contains("日本"));
    }

    [TestMethod]
    public void Map_UserDefined_MapsTheLinkBaseToTheHyperlinkBase()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "_PID_LINKBASE"), (3, "Keep"));
        section.Add(2, Typed.LpStr("https://example.test/links/")).Add(3, Typed.LpStr("x"));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(null, builder.ToArray());

        Assert.AreEqual("https://example.test/links/", properties.Extended.HyperlinkBase);
        Assert.IsFalse(properties.Custom.Contains("_PID_LINKBASE"));
        Assert.IsTrue(properties.Custom.Contains("Keep"));
    }

    [TestMethod]
    public void Map_UserDefined_MapsALinkBaseHeldAsAUnicodeBlob()
    {
        byte[] utf16 = System.Text.Encoding.Unicode.GetBytes("http://a.test/\0");
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "_PID_LINKBASE"));
        section.Add(2, Typed.Blob(utf16));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(null, builder.ToArray());

        Assert.AreEqual("http://a.test/", properties.Extended.HyperlinkBase);
    }

    [TestMethod]
    public void Map_UserDefined_PassesSensitivityLabelPropertiesThroughAsCustomProperties()
    {
        const string Prefix = "MSIP_Label_0a1b2c3d-0000-4000-8000-000000000001_";
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, Prefix + "Enabled"), (3, Prefix + "Name"), (4, Prefix + "SetDate"));
        section.Add(2, Typed.LpStr("true")).Add(3, Typed.LpStr("Confidential")).Add(4, Typed.LpStr("2024-01-01T00:00:00Z"));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink sink) = Map(null, builder.ToArray());

        Assert.AreEqual(3, properties.Custom.Count);
        Assert.IsTrue(properties.Custom[Prefix + "Enabled"].Value.TryGet(out string? enabled));
        Assert.AreEqual("true", enabled);
        Assert.IsTrue(properties.Custom[Prefix + "Name"].Value.TryGet(out string? label));
        Assert.AreEqual("Confidential", label);
        Assert.IsTrue(properties.Custom[Prefix + "SetDate"].Value.TryGet(out string? date));
        Assert.AreEqual("2024-01-01T00:00:00Z", date);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Map_UserDefined_SkipsAPropertyWithoutAName()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "Named"));
        section.Add(2, Typed.I4(1)).Add(3, Typed.I4(2));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(null, builder.ToArray());

        Assert.AreEqual(1, properties.Custom.Count);
        Assert.AreEqual(1, result.Skipped);
        CollectionAssert.AreEqual(s_ps2224, Codes(sink));
    }

    [TestMethod]
    public void Map_UserDefined_KeepsTheFirstOfTwoNamesThatDifferOnlyInCaseAndPreservesTheOther()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "Owner"), (3, "OWNER"));
        section.Add(2, Typed.LpStr("first")).Add(3, Typed.LpStr("second"));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(null, builder.ToArray());

        Assert.AreEqual(1, properties.Custom.Count);
        Assert.IsTrue(properties.Custom["owner"].Value.TryGet(out string? value));
        Assert.AreEqual("first", value);
        Assert.AreEqual(1, result.Preserved);
        CollectionAssert.AreEqual(s_ps0714, Codes(sink));
    }

    [TestMethod]
    public void Map_UserDefined_PreservesATypeTheCustomPropertyCannotHold()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "Big"), (3, "Vec"));
        section.Add(2, Typed.Raw(0x14, 1, 0, 0, 0, 0, 0, 0, 0)).Add(3, Typed.VectorLpStr(["a"]));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink _) = Map(null, builder.ToArray());

        Assert.AreEqual(0, properties.Custom.Count);
        Assert.AreEqual(2, result.Preserved);
        Assert.IsTrue(PropertySetMapper.TryDecodePreserved(properties.Preserved[0].Data.Span, out PreservedPropertyEntry first));
        Assert.AreEqual("Big", first.Name);
        Assert.AreEqual(s_userDefined, first.FormatId);
        Assert.AreEqual(2u, first.PropertyId);
    }

    // ---- Robustness ----

    [TestMethod]
    public void Map_SkipsACorruptOffsetAndMapsTheRest()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1252)
            .Add(2, Typed.LpStr("Title kept"))
            .Add(3, Typed.LpStr("lost"), offsetOverride: 0x00FFFFF0)
            .Add(4, Typed.LpStr("Author kept"));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink sink) = Map(builder.ToArray(), null);

        Assert.AreEqual("Title kept", properties.Core.Title);
        Assert.IsNull(properties.Core.Subject);
        Assert.AreEqual("Author kept", properties.Core.Creator);
        CollectionAssert.AreEqual(s_ps2224, Codes(sink));
    }

    [TestMethod]
    public void Map_MapsTheSectionsByFormatIdentifierWhateverTheStream()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(s_summary, 1252).Add(2, Typed.LpStr("T"));
        builder.AddSection(s_documentSummary, 1252).Add(7, Typed.I4(9));

        (DocumentProperties properties, PropertySetMapResult _, CollectingDiagnosticsSink _) = Map(builder.ToArray(), null);

        Assert.AreEqual("T", properties.Core.Title);
        Assert.AreEqual(9, properties.Extended.Slides);
    }

    [TestMethod]
    public void Map_IgnoresAnUnknownSection()
    {
        var builder = new PropertySetBuilder();
        builder.AddSection(Guid.NewGuid(), 1252).Add(2, Typed.LpStr("T"));

        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(builder.ToArray(), null);

        Assert.IsNull(properties.Core.Title);
        Assert.AreEqual(0, result.Mapped);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Map_GivesNothingForMissingStreams()
    {
        (DocumentProperties properties, PropertySetMapResult result, CollectingDiagnosticsSink sink) = Map(null, null);

        Assert.AreEqual(default, result);
        Assert.AreEqual(0, properties.Custom.Count);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void MapStreams_ReadsTheTwoStreamsOfACompoundFile()
    {
        var summary = new PropertySetBuilder();
        summary.AddSection(s_summary, 1252).Add(2, Typed.LpStr("From the file"));
        var documentSummary = new PropertySetBuilder();
        documentSummary.AddSection(s_documentSummary, 1252).Add(0xF, Typed.LpStr("Fabrikam"));
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1 });
        file.Root.AddStream("Current User").SetContent(new byte[] { 2 });
        file.Root.AddStream(PptStreamSet.SummaryInformationName).SetContent(summary.ToArray());
        file.Root.AddStream(PptStreamSet.DocumentSummaryInformationName).SetContent(documentSummary.ToArray());
        using var saveScope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), saveScope);
        output.Position = 0;

        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using var scope = new OperationScope(ResourceLimits.Server, reporter);
        using var opened = CompoundFile.Open(output, scope);
        var streams = PptStreamSet.Open(opened, null, reporter);
        var properties = new DocumentProperties();

        PropertySetMapResult result = PropertySetMapper.MapStreams(streams, properties, reporter);

        Assert.AreEqual("From the file", properties.Core.Title);
        Assert.AreEqual("Fabrikam", properties.Extended.Company);
        Assert.AreEqual(2, result.Mapped);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void EncodePreserved_RoundTrips()
    {
        byte[] bytes = PropertySetMapper.EncodePreserved(s_userDefined, 7, 932, "Naïve", [1, 2, 3]);

        Assert.IsTrue(PropertySetMapper.TryDecodePreserved(bytes, out PreservedPropertyEntry entry));
        Assert.AreEqual(s_userDefined, entry.FormatId);
        Assert.AreEqual(7u, entry.PropertyId);
        Assert.AreEqual(932, entry.CodePage);
        Assert.AreEqual("Naïve", entry.Name);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, entry.Raw);
        Assert.IsFalse(PropertySetMapper.TryDecodePreserved(bytes.AsSpan(0, bytes.Length - 1), out _));
        Assert.IsFalse(PropertySetMapper.TryDecodePreserved(bytes.AsSpan(0, 20), out _));
    }

    [TestMethod]
    public void Map_NeverFailsWhenEveryByteOfAValidFileIsDamaged()
    {
        var builder = new PropertySetBuilder();
        SectionBuilder section = builder.AddSection(s_userDefined, 1252);
        section.Dictionary((2, "A"), (3, "_PID_LINKBASE"));
        section.Add(2, Typed.LpStr("x")).Add(3, Typed.LpStr("y"));
        builder.AddSection(s_documentSummary, 1252)
            .Add(0xC, Typed.VectorVariant(Typed.LpStr("n"), Typed.I4(1)))
            .Add(0xD, Typed.VectorLpStr(["p"]));
        byte[] valid = builder.ToArray();

        for (int i = 0; i < valid.Length; i++)
        {
            byte[] copy = (byte[])valid.Clone();
            copy[i] = 0xFF;
            _ = Map(copy, copy);
            copy[i] = 0x00;
            _ = Map(copy, null);
        }
    }
}
