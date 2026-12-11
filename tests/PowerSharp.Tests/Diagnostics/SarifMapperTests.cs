// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using PowerSharp.Diagnostics.Sarif;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diagnostics;

/// <summary>
/// Tests of <see cref="DiagnosticSarifMapper"/> (T05.09.03, SR-DIA-005, TR-DIA-013): the mapping of severity, location, properties and
/// rules; determinism; and that the output validates against the SARIF 2.1.0 JSON schema stored under <c>tests/fixtures/schemas</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SarifMapperTests
{
    private const string SchemaPath = "tests/fixtures/schemas/sarif-schema-2.1.0-subset.json";

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void ToJson_Diagnostic_MapsToAResultWithTheFieldsOfSrDia005()
    {
        Diagnostic diagnostic = Sample(
            "PS0411",
            DiagnosticSeverity.Info,
            DiagnosticCategory.MinorFormattingLoss,
            "The value 120 of sz is outside the range of ST_Percentage and was clamped to 100.",
            new DiagnosticLocation(PartName: "/ppt/slides/slide3.xml", Line: 12, Column: 7, XmlPath: "/p:sld/p:cSld", SlideIndex: 2),
            elementRef: "s3.sp2",
            occurrences: 3);

        using JsonDocument log = Map([diagnostic], new DiagnosticSarifOptions { SourcePath = "decks/Quarterly Review.pptx" });

        JsonElement run = log.RootElement.GetProperty("runs")[0];
        JsonElement result = run.GetProperty("results")[0];
        Assert.AreEqual("PS0411", result.GetProperty("ruleId").GetString());
        Assert.AreEqual(0, result.GetProperty("ruleIndex").GetInt32());
        Assert.AreEqual("note", result.GetProperty("level").GetString());
        Assert.AreEqual("The value 120 of sz is outside the range of ST_Percentage and was clamped to 100.", result.GetProperty("message").GetProperty("text").GetString());
        JsonElement physical = result.GetProperty("locations")[0].GetProperty("physicalLocation");
        Assert.AreEqual("decks/Quarterly%20Review.pptx#/ppt/slides/slide3.xml", physical.GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.AreEqual(12, physical.GetProperty("region").GetProperty("startLine").GetInt32());
        Assert.AreEqual(7, physical.GetProperty("region").GetProperty("startColumn").GetInt32());
        JsonElement properties = result.GetProperty("properties");
        Assert.AreEqual("MinorFormattingLoss", properties.GetProperty("category").GetString());
        Assert.AreEqual("s3.sp2", properties.GetProperty("elementRef").GetString());
        Assert.AreEqual(3, properties.GetProperty("occurrences").GetInt32());
        Assert.AreEqual("/p:sld/p:cSld", properties.GetProperty("xmlPath").GetString());
        Assert.AreEqual(2, properties.GetProperty("slideIndex").GetInt32());
        Assert.IsFalse(properties.TryGetProperty("recordPath", out _), "A location member that is not known is not written.");
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void ToJson_Run_NamesTheToolAndTheColumnKind()
    {
        using JsonDocument log = Map([Sample("PS0411")], new DiagnosticSarifOptions { ToolVersion = "9.8.7", InformationUri = "https://example.test/PowerSharp" });

        Assert.AreEqual("2.1.0", log.RootElement.GetProperty("version").GetString());
        Assert.AreEqual(SarifSchemaUri, log.RootElement.GetProperty("$schema").GetString());
        JsonElement run = log.RootElement.GetProperty("runs")[0];
        JsonElement driver = run.GetProperty("tool").GetProperty("driver");
        Assert.AreEqual("PowerSharp", driver.GetProperty("name").GetString());
        Assert.AreEqual("9.8.7", driver.GetProperty("version").GetString());
        Assert.AreEqual("https://example.test/PowerSharp", driver.GetProperty("informationUri").GetString());
        Assert.AreEqual("utf16CodeUnits", run.GetProperty("columnKind").GetString());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void ToJson_Defaults_TakeTheVersionAndTheRepositoryFromTheCodeCatalog()
    {
        using JsonDocument log = Map([Sample("PS0411")], null);

        JsonElement driver = log.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver");
        Assert.AreEqual(PowerSharp.Diagnostics.CodeCatalog.PowerSharpVersion, driver.GetProperty("version").GetString());
        string helpUrl = driver.GetProperty("rules")[0].GetProperty("helpUri").GetString()!;
        Assert.StartsWith(driver.GetProperty("informationUri").GetString()! + "/blob/", helpUrl, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    [DataRow(DiagnosticSeverity.Info, "note")]
    [DataRow(DiagnosticSeverity.Warning, "warning")]
    [DataRow(DiagnosticSeverity.Error, "error")]
    [DataRow((DiagnosticSeverity)0, "warning")]
    [DataRow((DiagnosticSeverity)99, "warning")]
    public void Level_FollowsTheSeverity(DiagnosticSeverity severity, string expected)
    {
        using JsonDocument log = Map([Sample("PS0411", severity)], null);

        Assert.AreEqual(expected, log.RootElement.GetProperty("runs")[0].GetProperty("results")[0].GetProperty("level").GetString());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Region_NeedsALine_AndColumnsWithoutALineAreNotWritten()
    {
        Diagnostic[] diagnostics =
        [
            Sample("PS0411", location: new DiagnosticLocation(PartName: "/a.xml", Line: 4)),
            Sample("PS0412", location: new DiagnosticLocation(PartName: "/b.xml", Column: 9, ByteOffset: 1024)),
            Sample("PS0413", location: new DiagnosticLocation(PartName: "/c.xml", Line: 0, Column: 3)),
        ];

        using JsonDocument log = Map(diagnostics, null);

        JsonElement[] results = [.. log.RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray()];
        JsonElement withLine = results[0].GetProperty("locations")[0].GetProperty("physicalLocation");
        Assert.AreEqual(4, withLine.GetProperty("region").GetProperty("startLine").GetInt32());
        Assert.IsFalse(withLine.GetProperty("region").TryGetProperty("startColumn", out _));
        Assert.IsFalse(results[1].GetProperty("locations")[0].GetProperty("physicalLocation").TryGetProperty("region", out _));
        Assert.AreEqual(1024, results[1].GetProperty("properties").GetProperty("byteOffset").GetInt64());
        Assert.IsFalse(results[2].GetProperty("locations")[0].GetProperty("physicalLocation").TryGetProperty("region", out _));
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Locations_AreWrittenOnlyWhenAPartOrASourcePathIsKnown()
    {
        Diagnostic[] diagnostics =
        [
            Sample("PS0411"),
            Sample("PS0412", location: new DiagnosticLocation(XmlPath: "/p:sld")),
            Sample("PS0413", location: new DiagnosticLocation(PartName: "/ppt/presentation.xml")),
        ];

        using JsonDocument withoutSource = Map(diagnostics, null);
        using JsonDocument withSource = Map(diagnostics, new DiagnosticSarifOptions { SourcePath = "deck.pptx" });

        JsonElement[] bare = [.. withoutSource.RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray()];
        Assert.IsFalse(bare[0].TryGetProperty("locations", out _));
        Assert.IsFalse(bare[1].TryGetProperty("locations", out _));
        Assert.AreEqual("/ppt/presentation.xml", bare[2].GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString());
        JsonElement[] named = [.. withSource.RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray()];
        Assert.AreEqual("deck.pptx", named[0].GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.AreEqual("deck.pptx", named[1].GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.AreEqual("deck.pptx#/ppt/presentation.xml", named[2].GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("artifactLocation").GetProperty("uri").GetString());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    [DataRow("deck.pptx", "/ppt/slides/slide1.xml", "deck.pptx#/ppt/slides/slide1.xml")]
    [DataRow("dir\\sub dir\\deck.pptx", null, "dir/sub%20dir/deck.pptx")]
    [DataRow("C:\\decks\\q1 review.pptx", "/ppt/a.xml", "file:///C:/decks/q1%20review.pptx#/ppt/a.xml")]
    [DataRow("\\\\server\\share\\deck.pptx", null, "file://server/share/deck.pptx")]
    [DataRow("/home/user/deck.pptx", null, "/home/user/deck.pptx")]
    [DataRow("a#b?c%d.pptx", "/p?q#r.xml", "a%23b%3Fc%25d.pptx#/p?q%23r.xml")]
    [DataRow("d\u00E9ck.pptx", "/ppt/\u00E9.xml", "d%C3%A9ck.pptx#/ppt/%C3%A9.xml")]
    [DataRow("deck-1_2.v~3.pptx", null, "deck-1_2.v~3.pptx")]
    [DataRow(null, "/ppt/a b.xml", "/ppt/a%20b.xml")]
    [DataRow(null, "PowerPoint Document", "PowerPoint%20Document")]
    [DataRow("", "", null)]
    [DataRow(null, null, null)]
    public void ArtifactUri_IsTheSourcePathWithThePartNameAsFragment(string? sourcePath, string? partName, string? expected)
    {
        Assert.AreEqual(expected, DiagnosticSarifMapper.ArtifactUri(sourcePath, partName));
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Rules_AreTheRegistryEntriesOfTheCodesThatOccur_InCodeOrder()
    {
        Diagnostic[] diagnostics =
        [
            Sample("PSL3801", DiagnosticSeverity.Warning, DiagnosticCategory.KnownIssue),
            Sample("PS0411"),
            Sample("PSA3801", DiagnosticSeverity.Error, DiagnosticCategory.KnownIssue),
            Sample("PS0411"),
        ];

        using JsonDocument log = Map(diagnostics, null);

        JsonElement run = log.RootElement.GetProperty("runs")[0];
        JsonElement[] rules = [.. run.GetProperty("tool").GetProperty("driver").GetProperty("rules").EnumerateArray()];
        string[] expectedRules = ["PS0411", "PSA3801", "PSL3801"];
        CollectionAssert.AreEqual(expectedRules, rules.Select(r => r.GetProperty("id").GetString()).ToArray());
        JsonElement valueClamped = rules[0];
        Assert.AreEqual("ValueClamped", valueClamped.GetProperty("name").GetString());
        StringAssert.Contains(valueClamped.GetProperty("shortDescription").GetProperty("text").GetString(), "{value}");
        Assert.AreEqual("note", valueClamped.GetProperty("defaultConfiguration").GetProperty("level").GetString());
        StringAssert.EndsWith(valueClamped.GetProperty("helpUri").GetString(), "/docs/reference/codes.md#ps0411");
        PowerSharp.Diagnostics.CodeCatalog.TryGet(DiagnosticCode.Parse("PS0411"), out PowerSharp.Diagnostics.CodeInfo? info);
        Assert.AreEqual(info!.Remediation, valueClamped.GetProperty("help").GetProperty("markdown").GetString());
        Assert.IsFalse(valueClamped.GetProperty("help").GetProperty("text").GetString()!.Contains('`', StringComparison.Ordinal), "The plain text form of the help has no code span marks.");
        Assert.AreEqual("diagnostic", valueClamped.GetProperty("properties").GetProperty("kind").GetString());
        Assert.AreEqual(4, valueClamped.GetProperty("properties").GetProperty("chapter").GetInt32());
        Assert.AreEqual("MinorFormattingLoss", valueClamped.GetProperty("properties").GetProperty("category").GetString());
        Assert.IsFalse(rules[1].TryGetProperty("defaultConfiguration", out _), "An operation error has no default severity.");
        Assert.AreEqual("operationError", rules[1].GetProperty("properties").GetProperty("kind").GetString());
        Assert.AreEqual("lintRule", rules[2].GetProperty("properties").GetProperty("kind").GetString());
        Assert.AreEqual("warning", rules[2].GetProperty("defaultConfiguration").GetProperty("level").GetString());

        string[] indexed = [.. run.GetProperty("results").EnumerateArray().Select(r => rules[r.GetProperty("ruleIndex").GetInt32()].GetProperty("id").GetString()! + "=" + r.GetProperty("ruleId").GetString())];
        Assert.IsTrue(indexed.All(pair => pair.Split('=')[0] == pair.Split('=')[1]), "ruleIndex must point at the rule of ruleId: " + string.Join(", ", indexed));
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Rule_WithoutRemediationText_PointsAtTheCatalog()
    {
        PowerSharp.Diagnostics.CodeInfo? blank = PowerSharp.Diagnostics.CodeCatalog.All.FirstOrDefault(c => string.IsNullOrWhiteSpace(c.Remediation));
        Assert.IsNotNull(blank, "The seed catalog is expected to hold codes whose remediation is still to be written (FR-DIA-088, due by M2).");

        using JsonDocument log = Map([Sample(blank.Code.Value)], null);

        JsonElement help = log.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("rules")[0].GetProperty("help");
        StringAssert.Contains(help.GetProperty("markdown").GetString(), "No remediation text has been written for this code yet. See the [code catalog](" + blank.HelpUrl + ").");
        StringAssert.Contains(help.GetProperty("text").GetString(), blank.HelpUrl);
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Rule_OfAnUnregisteredCode_HasOnlyAnId()
    {
        using JsonDocument log = Map([Sample("PS9999")], null);

        JsonElement rule = log.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("rules")[0];
        Assert.AreEqual("PS9999", rule.GetProperty("id").GetString());
        Assert.AreEqual(1, rule.EnumerateObject().Count());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Results_AreSortedByCodePartLineAndColumn_AndEqualOnesKeepTheirOrder()
    {
        Diagnostic[] diagnostics =
        [
            Sample("PS0412", message: "second code"),
            Sample("PS0411", message: "b 3:1", location: new DiagnosticLocation(PartName: "/b.xml", Line: 3, Column: 1)),
            Sample("PS0411", message: "a 9:9", location: new DiagnosticLocation(PartName: "/a.xml", Line: 9, Column: 9)),
            Sample("PS0411", message: "a 2:5 first", location: new DiagnosticLocation(PartName: "/a.xml", Line: 2, Column: 5)),
            Sample("PS0411", message: "a 2:5 second", location: new DiagnosticLocation(PartName: "/a.xml", Line: 2, Column: 5)),
            Sample("PS0411", message: "a 2:1", location: new DiagnosticLocation(PartName: "/a.xml", Line: 2, Column: 1)),
            Sample("PS0411", message: "no location"),
        ];

        using JsonDocument log = Map(diagnostics, null);

        string[] messages = [.. log.RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray().Select(r => r.GetProperty("message").GetProperty("text").GetString()!)];
        string[] expected = ["no location", "a 2:1", "a 2:5 first", "a 2:5 second", "a 9:9", "b 3:1", "second code"];
        CollectionAssert.AreEqual(expected, messages);
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    [Requirement("TR-DIA-013")]
    public void ToJson_IsDeterministic_AndIndependentOfTheInputOrder()
    {
        Diagnostic[] diagnostics = Many();
        var options = new DiagnosticSarifOptions { SourcePath = "deck.pptx" };

        string first = DiagnosticSarifMapper.ToJson(diagnostics, options);
        string second = DiagnosticSarifMapper.ToJson(diagnostics, options);
        string reversed = DiagnosticSarifMapper.ToJson(diagnostics.Reverse().ToArray(), options);

        Assert.AreEqual(first, second);
        Assert.AreEqual(first, reversed);
        Assert.IsFalse(first.Contains('\r', StringComparison.Ordinal), "The log uses LF line ends.");
        Assert.IsTrue(first.EndsWith("}\n", StringComparison.Ordinal));
        Assert.IsFalse(first.StartsWith('\uFEFF'));
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Write_Stream_HoldsTheSameUtf8BytesAsToJson_AndLeavesTheStreamOpen()
    {
        Diagnostic[] diagnostics = Many();
        using var stream = new MemoryStream();

        DiagnosticSarifMapper.Write(diagnostics, stream, null);

        Assert.IsTrue(stream.CanWrite);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(DiagnosticSarifMapper.ToJson(diagnostics, null)), stream.ToArray());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void ToJson_TextWithQuotesAndNonAsciiCharacters_RoundTrips()
    {
        const string Message = "The name \"R\u00E9sum\u00E9 <b>\" & 'x' \\ \u4E2D\u6587 \uD83D\uDE00 was kept.";

        using JsonDocument log = Map([Sample("PS0411", message: Message)], null);

        Assert.AreEqual(Message, log.RootElement.GetProperty("runs")[0].GetProperty("results")[0].GetProperty("message").GetProperty("text").GetString());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void ToJson_NoDiagnostics_IsARunWithoutResults()
    {
        using JsonDocument log = Map([], null);

        JsonElement run = log.RootElement.GetProperty("runs")[0];
        Assert.AreEqual(0, run.GetProperty("results").GetArrayLength());
        Assert.AreEqual(0, run.GetProperty("tool").GetProperty("driver").GetProperty("rules").GetArrayLength());
    }

    [TestMethod]
    [Requirement("SR-DIA-005")]
    public void Mapper_NullArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DiagnosticSarifMapper.ToJson(null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => DiagnosticSarifMapper.Write([], null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => DiagnosticSarifMapper.Write(null!, new MemoryStream(), null));
        Assert.ThrowsExactly<ArgumentException>(() => DiagnosticSarifMapper.ToJson([Sample("PS0411"), null!], null));
    }

    [TestMethod]
    [Requirement("TR-DIA-013")]
    [TestCategory(TestCategories.Schema)]
    public void ToJson_ValidatesAgainstTheSarifSchema()
    {
        string json = DiagnosticSarifMapper.ToJson(Many(), new DiagnosticSarifOptions { SourcePath = "C:\\decks\\Quarterly Review.pptx" });

        IReadOnlyList<string> errors = Validate(json);

        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Take(20)));
    }

    [TestMethod]
    [Requirement("TR-DIA-013")]
    [TestCategory(TestCategories.Schema)]
    public void ToJson_OfEveryRegisteredCode_ValidatesAgainstTheSarifSchema()
    {
        Diagnostic[] diagnostics = [.. PowerSharp.Diagnostics.CodeCatalog.All.Select(c => Sample(c.Code.Value, c.Severity ?? DiagnosticSeverity.Error, c.Category ?? DiagnosticCategory.KnownIssue, location: new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", Line: 1, Column: 1)))];

        string json = DiagnosticSarifMapper.ToJson(diagnostics, null);

        IReadOnlyList<string> errors = Validate(json);

        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Take(20)));
        using var log = JsonDocument.Parse(json);
        Assert.AreEqual(diagnostics.Length, log.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("rules").GetArrayLength());
    }

    [TestMethod]
    [Requirement("TR-DIA-013")]
    [TestCategory(TestCategories.Schema)]
    [DataRow("\"version\": \"2.1.0\"", "\"version\": \"2.0.0\"", "version")]
    [DataRow("\"level\": \"note\"", "\"level\": \"fatal\"", "level")]
    [DataRow("\"startLine\": 12", "\"startLine\": 0", "startLine")]
    [DataRow("\"columnKind\": \"utf16CodeUnits\"", "\"columnKind\": \"bytes\"", "columnKind")]
    [DataRow("\"ruleIndex\": 0", "\"ruleIndex\": -5", "ruleIndex")]
    [DataRow("\"name\": \"PowerSharp\"", "\"nom\": \"PowerSharp\"", "driver")]
    public void SchemaCheck_RejectsABrokenLog(string find, string replace, string expectedPath)
    {
        string json = DiagnosticSarifMapper.ToJson(
            [Sample("PS0411", DiagnosticSeverity.Info, DiagnosticCategory.MinorFormattingLoss, location: new DiagnosticLocation(PartName: "/ppt/slides/slide3.xml", Line: 12, Column: 7))],
            new DiagnosticSarifOptions { SourcePath = "deck.pptx" });
        Assert.Contains(find, json, StringComparison.Ordinal, "The sample log no longer contains: " + find);

        IReadOnlyList<string> errors = Validate(json.Replace(find, replace, StringComparison.Ordinal));

        Assert.IsNotEmpty(errors, "The schema accepted: " + replace);
        Assert.IsTrue(errors.Any(e => e.Contains(expectedPath, StringComparison.Ordinal)), string.Join(Environment.NewLine, errors));
    }

    private static string SarifSchemaUri => "https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json";

    private static Diagnostic[] Many()
    {
        return
        [
            Sample("PS0411", DiagnosticSeverity.Info, DiagnosticCategory.MinorFormattingLoss, "Clamped.", new DiagnosticLocation(PartName: "/ppt/slides/slide3.xml", Line: 12, Column: 7, XmlPath: "/p:sld", SlideIndex: 2), "s3.sp2", 3),
            Sample("PS0411", DiagnosticSeverity.Info, DiagnosticCategory.MinorFormattingLoss, "Clamped again.", new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", Line: 2)),
            Sample("PS0102", DiagnosticSeverity.Warning, DiagnosticCategory.DataLoss, "Dropped."),
            Sample("PSL3801", DiagnosticSeverity.Warning, DiagnosticCategory.KnownIssue, "Slide has no title.", new DiagnosticLocation(SlideIndex: 4), "s5"),
            Sample("PSA3801", DiagnosticSeverity.Error, DiagnosticCategory.KnownIssue, "Stale.", new DiagnosticLocation(PartName: "deck.ppt", ByteOffset: 4096, RecordPath: "/Slide[1]/Text[2]", PageIndex: 0)),
            Sample("PS9999", DiagnosticSeverity.Error, DiagnosticCategory.KnownIssue, "Unregistered."),
        ];
    }

    private static Diagnostic Sample(
        string code,
        DiagnosticSeverity severity = DiagnosticSeverity.Info,
        DiagnosticCategory category = DiagnosticCategory.MinorFormattingLoss,
        string message = "A message.",
        DiagnosticLocation? location = null,
        string? elementRef = null,
        int occurrences = 1)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code),
            Severity = severity,
            Category = category,
            Message = message,
            Location = location,
            ElementRef = elementRef,
            Occurrences = occurrences,
            Arguments = ImmutableArray<KeyValuePair<string, string>>.Empty,
        };
    }

    private static JsonDocument Map(IEnumerable<Diagnostic> diagnostics, DiagnosticSarifOptions? options)
    {
        return JsonDocument.Parse(DiagnosticSarifMapper.ToJson(diagnostics, options));
    }

    private static IReadOnlyList<string> Validate(string json)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path(SchemaPath)));
        using var log = JsonDocument.Parse(json);
        return new MiniJsonSchema(schema.RootElement).Validate(log.RootElement);
    }
}
