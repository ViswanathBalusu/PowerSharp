// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Importing;

/// <summary>
/// Tests of the import report records and their source-generated JSON contract (T31.01.01, FR-IMP-006, FR-IMP-005, FR-IMP-504): exact
/// output, key order, ordering of the diagnostic counts, round trip, determinism, value semantics and the schema.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-006")]
public sealed class ImportReportTests
{
    private const string ExpectedJson =
        """{"source":"pdf","units":[{"unit":"page:1","created":"slide:256","modeUsed":"editable","fallbackReason":null,"shapes":3,"textBoxes":2,"pictures":1,"tables":0,"unmappedGlyphs":4,"fidelityScore":0.5},{"unit":"page:2","created":null,"modeUsed":"picture","fallbackReason":"imageOnly","shapes":0,"textBoxes":0,"pictures":1,"tables":0,"unmappedGlyphs":0,"fidelityScore":null}],"fontSubstitutions":[{"requestedFont":"Calibri","usedFamily":"Carlito","reason":"notEmbedded"},{"requestedFont":"Wingdings","usedFamily":"Noto Sans Symbols","reason":null}],"diagnosticCounts":{"PS3108":2,"PS3109":4,"PS3114":1},"overriddenPermissions":[]}""";

    private static readonly string[] s_ascendingCodes = ["PS3101", "PS3109", "PS3157"];
    private static readonly string[] s_twoCodes = ["PS3101", "PS3122"];
    private static readonly string[] s_reportKeys = ["source", "units", "fontSubstitutions", "diagnosticCounts", "overriddenPermissions"];

    private static readonly string[] s_unitKeys =
        ["unit", "created", "modeUsed", "fallbackReason", "shapes", "textBoxes", "pictures", "tables", "unmappedGlyphs", "fidelityScore"];

    private static ImportReport Sample()
    {
        return new ImportReport(
            ImportSourceKind.Pdf,
            [
                new ImportedUnitReport("page:1", ElementRef.Parse("slide:256"), "editable", null, 3, 2, 1, 0, 4, 0.5),
                new ImportedUnitReport("page:2", null, "picture", "imageOnly", 0, 0, 1, 0, 0, null),
            ],
            [
                new FontSubstitution("Calibri", "Carlito", "notEmbedded"),
                new FontSubstitution("Wingdings", "Noto Sans Symbols"),
            ],
            new Dictionary<string, int> { ["PS3114"] = 1, ["PS3108"] = 2, ["PS3109"] = 4 });
    }

    private static string Write(ImportReport report)
    {
        return JsonSerializer.Serialize(report, ImportJsonContext.Default.ImportReport);
    }

    [TestMethod]
    public void Serialize_Report_WritesCamelCaseKeysInDeclarationOrder()
    {
        string json = Write(Sample());

        Assert.AreEqual(ExpectedJson, json);
    }

    [TestMethod]
    public void Serialize_DiagnosticCounts_AreSortedByCodeWhateverTheInputOrder()
    {
        var ascending = new Dictionary<string, int> { ["PS3101"] = 1, ["PS3109"] = 2, ["PS3157"] = 3 };
        var descending = new Dictionary<string, int> { ["PS3157"] = 3, ["PS3109"] = 2, ["PS3101"] = 1 };
        ImportReport first = new(ImportSourceKind.Workbook, [], [], ascending);
        ImportReport second = new(ImportSourceKind.Workbook, [], [], descending);

        Assert.AreEqual(Write(first), Write(second));
        Assert.Contains("\"diagnosticCounts\":{\"PS3101\":1,\"PS3109\":2,\"PS3157\":3}", Write(second), StringComparison.Ordinal);
        CollectionAssert.AreEqual(s_ascendingCodes, second.DiagnosticCounts.Keys.ToArray());
    }

    [TestMethod]
    public void Serialize_Twice_GivesTheSameText()
    {
        Assert.AreEqual(Write(Sample()), Write(Sample()));
    }

    [TestMethod]
    public void RoundTrip_Report_KeepsEveryMember()
    {
        ImportReport original = Sample();

        ImportReport? read = JsonSerializer.Deserialize(Write(original), ImportJsonContext.Default.ImportReport);

        Assert.IsNotNull(read);
        Assert.AreEqual(ImportSourceKind.Pdf, read.Source);
        CollectionAssert.AreEqual(original.Units.ToArray(), read.Units.ToArray());
        CollectionAssert.AreEqual(original.FontSubstitutions.ToArray(), read.FontSubstitutions.ToArray());
        CollectionAssert.AreEqual(original.DiagnosticCounts.ToArray(), read.DiagnosticCounts.ToArray());
        Assert.AreEqual(ExpectedJson, Write(read));
    }

    [TestMethod]
    [DataRow(ImportSourceKind.Pdf, "pdf")]
    [DataRow(ImportSourceKind.Html, "html")]
    [DataRow(ImportSourceKind.Workbook, "workbook")]
    [DataRow(ImportSourceKind.Csv, "csv")]
    public void Serialize_SourceKind_IsItsLowerCaseToken(ImportSourceKind kind, string token)
    {
        string json = Write(new ImportReport(kind, [], [], new Dictionary<string, int>()));

        Assert.AreEqual("{\"source\":\"" + token + "\",\"units\":[],\"fontSubstitutions\":[],\"diagnosticCounts\":{},\"overriddenPermissions\":[]}", json);
        Assert.AreEqual(kind, JsonSerializer.Deserialize(json, ImportJsonContext.Default.ImportReport)!.Source);
    }

    [TestMethod]
    public void ToJson_Report_IsTheContractText()
    {
        Assert.AreEqual(ExpectedJson, Sample().ToJson());
    }

    [TestMethod]
    public void FromJson_ToJsonText_ReturnsAnEqualReport()
    {
        var read = ImportReport.FromJson(Sample().ToJson());

        Assert.AreEqual(ExpectedJson, read.ToJson());
        CollectionAssert.AreEqual(Sample().Units.ToArray(), read.Units.ToArray());
    }

    [TestMethod]
    public void FromJson_NullText_ThrowsArgumentNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ImportReport.FromJson(null!));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("null")]
    [DataRow("{")]
    [DataRow("""{"source":"pdf","units":[],"fontSubstitutions":[],"diagnosticCounts":{"PS3109":-1},"overriddenPermissions":[]}""")]
    [DataRow("""{"source":"pdf","units":[null],"fontSubstitutions":[],"diagnosticCounts":{},"overriddenPermissions":[]}""")]
    public void FromJson_TextThatIsNotAReport_ThrowsJsonException(string text)
    {
        Assert.ThrowsExactly<JsonException>(() => ImportReport.FromJson(text));
    }

    [TestMethod]
    public void Deserialize_MissingProperty_Throws()
    {
        const string Json = """{"source":"pdf","units":[],"diagnosticCounts":{},"overriddenPermissions":[]}""";

        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(Json, ImportJsonContext.Default.ImportReport));
    }

    [TestMethod]
    public void Deserialize_UnknownSourceToken_Throws()
    {
        const string Json = """{"source":"docx","units":[],"fontSubstitutions":[],"diagnosticCounts":{},"overriddenPermissions":[]}""";

        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(Json, ImportJsonContext.Default.ImportReport));
    }

    [TestMethod]
    public void Deserialize_ElementRefThatIsNotCanonical_Throws()
    {
        const string Json = """{"unit":"page:1","created":"not a ref","modeUsed":null,"fallbackReason":null,"shapes":0,"textBoxes":0,"pictures":0,"tables":0,"unmappedGlyphs":0,"fidelityScore":null}""";

        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(Json, ImportJsonContext.Default.ImportedUnitReport));
    }

    [TestMethod]
    public void Constructor_CopiesTheLists()
    {
        List<ImportedUnitReport> units = [new("page:1", null, null, null, 1, 0, 0, 0, 0, null)];
        Dictionary<string, int> counts = new() { ["PS3109"] = 1 };
        ImportReport report = new(ImportSourceKind.Pdf, units, [], counts);

        units.Add(new ImportedUnitReport("page:2", null, null, null, 0, 0, 0, 0, 0, null));
        counts["PS3101"] = 5;

        Assert.HasCount(1, report.Units);
        Assert.HasCount(1, report.DiagnosticCounts);
    }

    [TestMethod]
    public void With_DiagnosticCounts_IsSortedLikeTheConstructorArgument()
    {
        ImportReport report = Sample() with { DiagnosticCounts = new Dictionary<string, int> { ["PS3122"] = 1, ["PS3101"] = 2 } };

        CollectionAssert.AreEqual(s_twoCodes, report.DiagnosticCounts.Keys.ToArray());
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImportReport(ImportSourceKind.Pdf, null!, [], new Dictionary<string, int>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImportReport(ImportSourceKind.Pdf, [], null!, new Dictionary<string, int>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImportReport(ImportSourceKind.Pdf, [], [], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImportReport(ImportSourceKind.Pdf, [null!], [], new Dictionary<string, int>()));
    }

    [TestMethod]
    public void Constructor_NegativeCount_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new ImportReport(ImportSourceKind.Pdf, [], [], new Dictionary<string, int> { ["PS3109"] = -1 }));
    }

    [TestMethod]
    public void Report_HoldsNoPathOrUserName()
    {
        // The records have no member that could hold a path or a user name, which FR-IMP-504 asks for: the JSON keys are the whole surface.
        var schema = (JsonObject)JsonSchemaExporter.GetJsonSchemaAsNode(ImportJsonContext.Default.ImportReport);
        string text = schema.ToJsonString();

        foreach (string forbidden in new[] { "path", "file", "user", "uri", "url" })
        {
            Assert.DoesNotContain("\"" + forbidden, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [TestMethod]
    public void Schema_IsExportableAndNamesTheMembers()
    {
        JsonNode schema = JsonSchemaExporter.GetJsonSchemaAsNode(ImportJsonContext.Default.ImportReport);

        var properties = (JsonObject)schema["properties"]!;
        CollectionAssert.AreEqual(
            s_reportKeys,
            properties.Select(static pair => pair.Key).ToArray());
        var unit = (JsonObject)schema["properties"]!["units"]!["items"]!["properties"]!;
        CollectionAssert.AreEqual(
            s_unitKeys,
            unit.Select(static pair => pair.Key).ToArray());
        Assert.AreEqual(4, ((JsonArray)schema["properties"]!["source"]!["enum"]!).Count);
    }

    [TestMethod]
    public void Schema_SameContext_GivesTheSameSchemaText()
    {
        string first = JsonSchemaExporter.GetJsonSchemaAsNode(ImportJsonContext.Default.ImportReport).ToJsonString();
        string second = JsonSchemaExporter.GetJsonSchemaAsNode(ImportJsonContext.Default.ImportReport).ToJsonString();

        Assert.AreEqual(first, second);
    }
}
