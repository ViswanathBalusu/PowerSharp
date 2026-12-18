// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected lists are one-off literals of single tests.
#pragma warning disable CA1861

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfMetaWriter"/> (T23.17.05, FR-ODP-389, FR-ODP-324, FR-ODP-325, table 5.14): the document properties become the elements of
/// <c>meta.xml</c> by the reverse of the reader's table. The expected values are the literals of the table and of the ODF element names; the XML is
/// parsed with the framework, and the round-trip tests read the written part back with an independent reader that applies table 5.14 forwards.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-389")]
[Requirement("FR-ODP-324")]
[Requirement("FR-ODP-325")]
public sealed class OdfMetaWriterTests
{
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_meta = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    private static readonly XNamespace s_dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";

    private sealed class Run : IDisposable
    {
        public Run(OdfVersion version = OdfVersion.Odf13, OdfExtensions extensions = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Profile = new OdfTargetProfile(version, extensions);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfTargetProfile Profile { get; }

        public byte[] Bytes(DocumentProperties properties, string? generator = null)
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(buffer, OdfRootKind.Meta, Profile.Version, xml => OdfMetaWriter.Write(xml, properties, Profile, Scope, generator), Scope);
            return buffer.ToArray();
        }

        public XElement Meta(DocumentProperties properties, string? generator = null)
        {
            return XElement.Parse(Encoding.UTF8.GetString(Bytes(properties, generator))).Element(s_office + "meta")!;
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string[] Values(XElement meta, XName name)
    {
        return [.. meta.Elements(name).Select(static e => e.Value)];
    }

    private static string Value(XElement meta, XName name)
    {
        return meta.Elements(name).Single().Value;
    }

    private static PreservedPayload OdfElement(string xml, string localName, string prefix = "meta", string uri = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0")
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Odf,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            uri,
            localName,
            xml,
            prefix,
            [
                new PreservedNamespace("meta", "urn:oasis:names:tc:opendocument:xmlns:meta:1.0"),
                new PreservedNamespace("office", "urn:oasis:names:tc:opendocument:xmlns:office:1.0"),
                new PreservedNamespace("xlink", "http://www.w3.org/1999/xlink"),
            ]);
    }

    // The independent reader: table 5.14 forwards, FR-ODP-324 and FR-ODP-325.
    private static DocumentProperties Read(XElement meta)
    {
        var properties = new DocumentProperties();
        CoreProperties core = properties.Core;
        core.Title = meta.Element(s_dc + "title")?.Value;
        core.Subject = meta.Element(s_dc + "subject")?.Value;
        core.Description = meta.Element(s_dc + "description")?.Value;
        string[] keywords = Values(meta, s_meta + "keyword");
        core.Keywords = keywords.Length == 0 ? null : string.Join("; ", keywords);
        core.Creator = meta.Element(s_meta + "initial-creator")?.Value;
        core.LastModifiedBy = meta.Element(s_dc + "creator")?.Value;
        core.Created = Date(meta, s_meta + "creation-date");
        core.Modified = Date(meta, s_dc + "date");
        core.LastPrinted = Date(meta, s_meta + "print-date");
        properties.Extended.Template = meta.Element(s_meta + "template") is { } template ? (string?)template.Attribute(s_xlink + "href") : null;
        core.Revision = meta.Element(s_meta + "editing-cycles")?.Value;
        if (meta.Element(s_meta + "editing-duration") is { } duration)
        {
            // Only the PT<seconds>S form that the writer uses is read.
            string seconds = duration.Value[2..^1];
            properties.Extended.TotalEditingTime = TimeSpan.FromSeconds(double.Parse(seconds, CultureInfo.InvariantCulture));
        }

        core.Language = meta.Element(s_dc + "language")?.Value;
        foreach (XElement user in meta.Elements(s_meta + "user-defined"))
        {
            string name = (string)user.Attribute(s_meta + "name")!;
            string type = (string)user.Attribute(s_meta + "value-type")!;
            PropertyValue value = type switch
            {
                "float" or "percentage" or "currency" => PropertyValue.From(double.Parse(user.Value, CultureInfo.InvariantCulture)),
                "date" => PropertyValue.From(DateTimeOffset.Parse(user.Value, CultureInfo.InvariantCulture)),
                "boolean" => PropertyValue.From(user.Value == "true"),
                _ => PropertyValue.From(user.Value),
            };
            _ = properties.Custom.Set(name, value);
        }

        return properties;
    }

    private static DateTimeOffset? Date(XElement meta, XName name)
    {
        return meta.Element(name) is { } element ? DateTimeOffset.Parse(element.Value, CultureInfo.InvariantCulture) : null;
    }

    // ---- Core properties by table 5.14 ----

    [TestMethod]
    public void Write_CoreProperties_AreWrittenByTheReverseOfTable514()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        CoreProperties core = properties.Core;
        core.Title = "Quarterly review";
        core.Subject = "Finance";
        core.Description = "Notes & figures";
        core.Keywords = "alpha; beta,gamma ;; delta ,";
        core.Creator = "Ada Lovelace";
        core.LastModifiedBy = "Grace Hopper";
        core.Created = new DateTimeOffset(2024, 3, 5, 10, 30, 15, TimeSpan.Zero);
        core.Modified = new DateTimeOffset(2025, 11, 30, 23, 59, 58, TimeSpan.FromHours(2));
        core.LastPrinted = new DateTimeOffset(2025, 12, 1, 8, 0, 0, TimeSpan.FromMinutes(-210));
        core.Language = "en-US";
        core.Revision = "17";
        properties.Extended.Template = "corporate.otp";
        properties.Extended.TotalEditingTime = TimeSpan.FromSeconds(3723);

        XElement meta = run.Meta(properties);

        Assert.AreEqual("Quarterly review", Value(meta, s_dc + "title"));
        Assert.AreEqual("Finance", Value(meta, s_dc + "subject"));
        Assert.AreEqual("Notes & figures", Value(meta, s_dc + "description"));
        CollectionAssert.AreEqual(new[] { "alpha", "beta", "gamma", "delta" }, Values(meta, s_meta + "keyword"));
        Assert.AreEqual("Ada Lovelace", Value(meta, s_meta + "initial-creator"));
        Assert.AreEqual("Grace Hopper", Value(meta, s_dc + "creator"));
        Assert.AreEqual("2024-03-05T10:30:15Z", Value(meta, s_meta + "creation-date"));
        Assert.AreEqual("2025-11-30T23:59:58+02:00", Value(meta, s_dc + "date"));
        Assert.AreEqual("2025-12-01T08:00:00-03:30", Value(meta, s_meta + "print-date"));
        Assert.AreEqual("en-US", Value(meta, s_dc + "language"));
        Assert.AreEqual("17", Value(meta, s_meta + "editing-cycles"));
        Assert.AreEqual("PT3723S", Value(meta, s_meta + "editing-duration"));
        XElement template = meta.Element(s_meta + "template")!;
        Assert.AreEqual("corporate.otp", (string?)template.Attribute(s_xlink + "href"));
        Assert.AreEqual("corporate.otp", (string?)template.Attribute(s_xlink + "title"));
        Assert.AreEqual("simple", (string?)template.Attribute(s_xlink + "type"));
    }

    [TestMethod]
    public void Write_ReadBackEqualsTheModel_ForEveryPropertyOfTheTable()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Core.Title = "T";
        properties.Core.Subject = "S";
        properties.Core.Description = "D";
        properties.Core.Keywords = "one; two";
        properties.Core.Creator = "C";
        properties.Core.LastModifiedBy = "M";
        properties.Core.Created = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5));
        properties.Core.Modified = new DateTimeOffset(2021, 6, 7, 8, 9, 10, TimeSpan.Zero);
        properties.Core.LastPrinted = new DateTimeOffset(2022, 12, 31, 23, 59, 59, TimeSpan.FromHours(1));
        properties.Core.Language = "de-DE";
        properties.Core.Revision = "3";
        properties.Extended.Template = "t.otp";
        properties.Extended.TotalEditingTime = TimeSpan.FromSeconds(90);

        DocumentProperties back = Read(run.Meta(properties));

        Assert.AreEqual(properties.Core.Title, back.Core.Title);
        Assert.AreEqual(properties.Core.Subject, back.Core.Subject);
        Assert.AreEqual(properties.Core.Description, back.Core.Description);
        Assert.AreEqual(properties.Core.Keywords, back.Core.Keywords);
        Assert.AreEqual(properties.Core.Creator, back.Core.Creator);
        Assert.AreEqual(properties.Core.LastModifiedBy, back.Core.LastModifiedBy);
        Assert.AreEqual(properties.Core.Created, back.Core.Created);
        Assert.AreEqual(properties.Core.Created!.Value.Offset, back.Core.Created!.Value.Offset);
        Assert.AreEqual(properties.Core.Modified, back.Core.Modified);
        Assert.AreEqual(properties.Core.LastPrinted, back.Core.LastPrinted);
        Assert.AreEqual(properties.Core.LastPrinted!.Value.Offset, back.Core.LastPrinted!.Value.Offset);
        Assert.AreEqual(properties.Core.Language, back.Core.Language);
        Assert.AreEqual(properties.Core.Revision, back.Core.Revision);
        Assert.AreEqual(properties.Extended.Template, back.Extended.Template);
        Assert.AreEqual(properties.Extended.TotalEditingTime, back.Extended.TotalEditingTime);
    }

    [TestMethod]
    public void Write_ADateKeepsItsFractionOfASecond()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Core.Created = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(1_234_500);
        properties.Core.Modified = new DateTimeOffset(2024, 1, 1, 0, 0, 1, TimeSpan.Zero).AddTicks(5_000_000);

        XElement meta = run.Meta(properties);

        Assert.AreEqual("2024-01-01T00:00:00.12345Z", Value(meta, s_meta + "creation-date"));
        Assert.AreEqual("2024-01-01T00:00:01.5Z", Value(meta, s_dc + "date"));
    }

    [TestMethod]
    public void Write_ADeclaredEmptyStringIsWrittenAndAnAbsentOneIsNot()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Core.Title = string.Empty;

        XElement meta = run.Meta(properties);

        Assert.AreEqual(string.Empty, Value(meta, s_dc + "title"));
        Assert.IsNull(meta.Element(s_dc + "subject"));
        Assert.IsNull(meta.Element(s_meta + "initial-creator"));
        Assert.IsNull(meta.Element(s_meta + "document-statistic"));
        Assert.IsNull(meta.Element(s_meta + "template"));
    }

    [TestMethod]
    public void Write_AnUnparsableRevisionAndANegativeEditingTimeAreHandled()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Core.Revision = "r2";
        properties.Extended.TotalEditingTime = TimeSpan.FromMinutes(-5);

        XElement meta = run.Meta(properties);

        Assert.IsNull(meta.Element(s_meta + "editing-cycles"));
        Assert.AreEqual("PT0S", Value(meta, s_meta + "editing-duration"));
        Assert.AreEqual("odf.meta.revision", run.Profile.GetOmissions().Single().Feature);
    }

    // ---- Generator ----

    [TestMethod]
    public void Generator_IsPowerSharpAndTheVersionOfTheLibrary()
    {
        using var run = new Run();
        var properties = new DocumentProperties();

        XElement meta = run.Meta(properties);
        string generator = Value(meta, s_meta + "generator");

        Assert.AreEqual(OdfMetaWriter.Generator, generator);
        Assert.IsTrue(generator.StartsWith("PowerSharp/", StringComparison.Ordinal), generator);
        Assert.IsTrue(char.IsAsciiDigit(generator["PowerSharp/".Length]), generator);
        Assert.IsFalse(generator.Contains('+', StringComparison.Ordinal), generator);
        Assert.AreEqual("PowerSharp/9.9.9", Value(run.Meta(properties, "PowerSharp/9.9.9"), s_meta + "generator"));
    }

    // ---- Statistics ----

    [TestMethod]
    public void Write_StatisticsBecomeTheDocumentStatisticElement()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Extended.Slides = 12;
        properties.Extended.Paragraphs = 40;
        properties.Extended.Words = 250;
        properties.Extended.Characters = 1200;
        properties.Extended.CharactersWithSpaces = 1450;

        XElement statistic = run.Meta(properties).Element(s_meta + "document-statistic")!;

        Assert.AreEqual("12", (string?)statistic.Attribute(s_meta + "page-count"));
        Assert.AreEqual("40", (string?)statistic.Attribute(s_meta + "paragraph-count"));
        Assert.AreEqual("250", (string?)statistic.Attribute(s_meta + "word-count"));
        Assert.AreEqual("1450", (string?)statistic.Attribute(s_meta + "character-count"));
        Assert.AreEqual("1200", (string?)statistic.Attribute(s_meta + "non-whitespace-character-count"));
    }

    // ---- Custom properties (FR-ODP-325) ----

    [TestMethod]
    public void Write_EveryPropertyKindHasItsOdfType_AndReadsBackEqual()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("text", PropertyValue.From("line & <tag>"));
        _ = properties.Custom.Set("flag", PropertyValue.From(true));
        _ = properties.Custom.Set("when", PropertyValue.From(new DateTimeOffset(2023, 5, 6, 7, 8, 9, TimeSpan.FromHours(9))));
        _ = properties.Custom.Set("i32", PropertyValue.From(-42));
        _ = properties.Custom.Set("i64", PropertyValue.From(9_000_000_000L));
        _ = properties.Custom.Set("u32", PropertyValue.From(4_000_000_000U));
        _ = properties.Custom.Set("u64", PropertyValue.From(18_000_000_000_000_000_000UL));
        _ = properties.Custom.Set("dbl", PropertyValue.From(2.5));
        _ = properties.Custom.Set("sgl", PropertyValue.From(0.25F));
        _ = properties.Custom.Set("dec", PropertyValue.From(12.50m));
        _ = properties.Custom.Set("cur", PropertyValue.FromCurrency(3.1415m));
        _ = properties.Custom.Set("guid", PropertyValue.From(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e")));

        XElement meta = run.Meta(properties);

        var types = meta.Elements(s_meta + "user-defined").ToDictionary(static e => (string)e.Attribute(s_meta + "name")!, static e => (string)e.Attribute(s_meta + "value-type")!);
        Assert.AreEqual("string", types["text"]);
        Assert.AreEqual("boolean", types["flag"]);
        Assert.AreEqual("date", types["when"]);
        foreach (string number in new[] { "i32", "i64", "u32", "u64", "dbl", "sgl", "dec", "cur" })
        {
            Assert.AreEqual("float", types[number], number);
        }

        Assert.AreEqual("string", types["guid"]);
        string[] texts = [.. meta.Elements(s_meta + "user-defined").Select(static e => e.Value)];
        CollectionAssert.AreEqual(
            new[]
            {
                "line & <tag>", "true", "2023-05-06T07:08:09+09:00", "-42", "9000000000", "4000000000", "18000000000000000000", "2.5", "0.25", "12.50", "3.1415",
                "0f8fad5b-d9cb-469f-a165-70867728950e",
            },
            texts);

        DocumentProperties back = Read(meta);
        Assert.AreEqual(PropertyValue.From("line & <tag>"), back.Custom["text"].Value);
        Assert.AreEqual(PropertyValue.From(true), back.Custom["flag"].Value);
        Assert.AreEqual(properties.Custom["when"].Value, back.Custom["when"].Value);
        Assert.AreEqual(PropertyValue.From(-42.0), back.Custom["i32"].Value);
        Assert.AreEqual(PropertyValue.From(2.5), back.Custom["dbl"].Value);
        Assert.AreEqual(PropertyValue.From(12.5), back.Custom["dec"].Value);
        Assert.AreEqual(PropertyValue.From(3.1415), back.Custom["cur"].Value);
        CollectionAssert.AreEqual(
            new[] { "text", "flag", "when", "i32", "i64", "u32", "u64", "dbl", "sgl", "dec", "cur", "guid" },
            back.Custom.Select(static p => p.Name).ToArray());
    }

    [TestMethod]
    public void Write_NonFiniteNumbersAreStrings_AndKindsWithoutAnOdfFormAreOmittedAndReported()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        _ = properties.Custom.Set("nan", PropertyValue.From(double.NaN));
        _ = properties.Custom.Set("inf", PropertyValue.From(double.PositiveInfinity));
        _ = properties.Custom.Set("ninf", PropertyValue.From(float.NegativeInfinity));
        _ = properties.Custom.Set("blob", PropertyValue.From(new byte[] { 1, 2, 3 }));
        _ = properties.Custom.Set("err", PropertyValue.FromError(0x800A0007));
        _ = properties.Custom.Set("raw", PropertyValue.FromRaw("<vt:vector xmlns:vt=\"urn:x\" size=\"0\" baseType=\"i4\"/>"));
        _ = properties.Custom.Set("after", PropertyValue.From("kept"));

        XElement meta = run.Meta(properties);

        string[] names = [.. meta.Elements(s_meta + "user-defined").Select(static e => (string)e.Attribute(s_meta + "name")!)];
        CollectionAssert.AreEqual(new[] { "nan", "inf", "ninf", "after" }, names);
        string[] texts = [.. meta.Elements(s_meta + "user-defined").Select(static e => e.Value)];
        CollectionAssert.AreEqual(new[] { "NaN", "Infinity", "-Infinity", "kept" }, texts);
        Assert.IsTrue(meta.Elements(s_meta + "user-defined").Take(3).All(static e => (string?)e.Attribute(s_meta + "value-type") == "string"));
        string[] omitted = [.. run.Profile.GetOmissions().Select(static l => l.Feature)];
        CollectionAssert.AreEqual(new[] { "odf.meta.userDefined.blob", "odf.meta.userDefined.error", "odf.meta.userDefined.raw" }, omitted);
    }

    [TestMethod]
    public void Write_ARememberedOdfTypeIsKeptWhenTheValueStillFitsIt()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        CustomProperty percent = properties.Custom.Set("percent", PropertyValue.From(0.5));
        percent.Preserved.Add(ValueType("percentage"));
        CustomProperty time = properties.Custom.Set("time", PropertyValue.From("PT1H30M"));
        time.Preserved.Add(ValueType("time"));
        CustomProperty badTime = properties.Custom.Set("badTime", PropertyValue.From("not a duration"));
        badTime.Preserved.Add(ValueType("time"));
        CustomProperty textAsPercent = properties.Custom.Set("text", PropertyValue.From("x"));
        textAsPercent.Preserved.Add(ValueType("percentage"));

        XElement meta = run.Meta(properties);

        var types = meta.Elements(s_meta + "user-defined").ToDictionary(static e => (string)e.Attribute(s_meta + "name")!, static e => (string)e.Attribute(s_meta + "value-type")!);
        Assert.AreEqual("percentage", types["percent"]);
        Assert.AreEqual("time", types["time"]);
        Assert.AreEqual("string", types["badTime"]);
        Assert.AreEqual("string", types["text"]);
        Assert.AreEqual("PT1H30M", meta.Elements(s_meta + "user-defined").Single(static e => (string?)e.Attribute(s_meta + "name") == "time").Value);
    }

    private static PreservedPayload ValueType(string type)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Odf, PreservedKind.Attribute, PreservedAnchor.Attributes, "urn:oasis:names:tc:opendocument:xmlns:meta:1.0", "value-type", type, "meta");
    }

    // ---- Preserved content (FR-ODP-324) ----

    [TestMethod]
    public void Write_PreservedMetaElementsAreWrittenBack_AndAPreservedStatisticReplacesTheGeneratedOne()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Extended.Slides = 5;
        properties.Core.Preserved.Add(OdfElement("<meta:printed-by>Operator</meta:printed-by>", "printed-by"));
        properties.Core.Preserved.Add(OdfElement("<meta:hyperlink-behaviour office:target-frame-name=\"_blank\" xlink:show=\"new\"/>", "hyperlink-behaviour"));
        properties.Core.Preserved.Add(OdfElement("<meta:auto-reload xlink:href=\"http://example.com/\" meta:delay=\"PT5S\"/>", "auto-reload"));
        properties.Core.Preserved.Add(OdfElement("<meta:document-statistic meta:page-count=\"99\" meta:object-count=\"7\"/>", "document-statistic"));

        XElement meta = run.Meta(properties);

        Assert.AreEqual("Operator", Value(meta, s_meta + "printed-by"));
        XElement hyperlink = meta.Element(s_meta + "hyperlink-behaviour")!;
        Assert.AreEqual("_blank", (string?)hyperlink.Attribute(s_office + "target-frame-name"));
        Assert.AreEqual("new", (string?)hyperlink.Attribute(s_xlink + "show"));
        XElement reload = meta.Element(s_meta + "auto-reload")!;
        Assert.AreEqual("http://example.com/", (string?)reload.Attribute(s_xlink + "href"));
        Assert.AreEqual("PT5S", (string?)reload.Attribute(s_meta + "delay"));
        XElement statistic = meta.Elements(s_meta + "document-statistic").Single();
        Assert.AreEqual("99", (string?)statistic.Attribute(s_meta + "page-count"));
        Assert.AreEqual("7", (string?)statistic.Attribute(s_meta + "object-count"));
    }

    [TestMethod]
    public void Write_PreservedForeignElementsFollowTheTargetProfile()
    {
        var properties = new DocumentProperties();
        properties.Core.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Odf,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            "urn:example:custom",
            "stamp",
            "<x:stamp>42</x:stamp>",
            "x",
            [new PreservedNamespace("x", "urn:example:custom")]));

        using (var open = new Run())
        {
            XElement meta = open.Meta(properties);
            Assert.AreEqual("42", meta.Element(XNamespace.Get("urn:example:custom") + "stamp")!.Value);
        }

        using var strict = new Run(OdfVersion.Odf13, OdfExtensions.None);
        XElement strictMeta = strict.Meta(properties);
        Assert.IsNull(strictMeta.Element(XNamespace.Get("urn:example:custom") + "stamp"));
        Assert.AreEqual("odf.foreign", strict.Profile.GetOmissions().Single().Feature);
    }

    // ---- Part, determinism, characters ----

    [TestMethod]
    public void Write_IsDeterministic_AndDeclaresOnlyTheNamespacesItUses()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Core.Title = "T";
        properties.Core.Created = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _ = properties.Custom.Set("a", PropertyValue.From(1));

        byte[] first = run.Bytes(properties, "PowerSharp/1.0.0");
        byte[] second = run.Bytes(properties, "PowerSharp/1.0.0");

        CollectionAssert.AreEqual(first, second);
        var root = XElement.Parse(Encoding.UTF8.GetString(first));
        Assert.AreEqual(s_office + "document-meta", root.Name);
        Assert.AreEqual("1.3", (string?)root.Attribute(s_office + "version"));
        string[] declared = [.. root.Attributes().Where(static a => a.IsNamespaceDeclaration).Select(static a => a.Name.LocalName).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(new[] { "dc", "meta", "office" }, declared);
    }

    [TestMethod]
    public void Write_DropsCharactersThatXmlForbids()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        properties.Core.Title = "a\u0001b\ud800c";
        _ = properties.Custom.Set("na\u0002me", PropertyValue.From("v\u0003al"));

        XElement meta = run.Meta(properties);

        Assert.AreEqual("abc", Value(meta, s_dc + "title"));
        XElement user = meta.Element(s_meta + "user-defined")!;
        Assert.AreEqual("name", (string?)user.Attribute(s_meta + "name"));
        Assert.AreEqual("val", user.Value);
    }

    [TestMethod]
    public void Write_RejectsNullArguments()
    {
        using var run = new Run();
        var properties = new DocumentProperties();
        using var buffer = new MemoryStream();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfXmlPartWriter.Write(buffer, OdfRootKind.Meta, OdfVersion.Odf13, xml => OdfMetaWriter.Write(xml, null!, run.Profile, run.Scope), run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfXmlPartWriter.Write(buffer, OdfRootKind.Meta, OdfVersion.Odf13, xml => OdfMetaWriter.Write(xml, properties, null!, run.Scope), run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfXmlPartWriter.Write(buffer, OdfRootKind.Meta, OdfVersion.Odf13, xml => OdfMetaWriter.Write(xml, properties, run.Profile, null!), run.Scope));
    }
}
