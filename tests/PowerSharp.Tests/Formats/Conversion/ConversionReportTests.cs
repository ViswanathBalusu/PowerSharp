// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Conversion;

/// <summary>
/// Tests of the conversion report types (T22.22.01, IR-PPT-002, FR-PPT-350): aggregation per (code, feature) with occurrences and first target,
/// the source-generated JSON contract and its schema, one diagnostic per pair, the collector and the save options that use it. The expected
/// JSON text and the expected sums are written out by hand from the rules of spec 22 section 3.3, not read back from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-350")]
[Requirement("IR-PPT-002")]
public sealed class ConversionReportTests
{
    private const string ExpectedJson =
        """{"sourceFormat":"pptx","targetFormat":"ppt","losses":[{"code":"PS2240","kind":"clamped","severity":"info","feature":"text.level","target":null,"occurrences":3,"action":"written as level 5"},{"code":"PS2241","kind":"approximated","severity":"major","feature":"effect.bevel","target":"slide:256","occurrences":1,"action":"flat"},{"code":"PS2241","kind":"dropped","severity":"major","feature":"effect.glow","target":"slide:257","occurrences":3,"action":"omitted"}]}""";

    private static readonly string[] s_reportKeys = ["sourceFormat", "targetFormat", "losses"];

    private static readonly string[] s_lossKeys = ["code", "kind", "severity", "feature", "target", "occurrences", "action"];

    private static readonly string[] s_sampleOrder = ["PS2240/text.level", "PS2241/effect.bevel", "PS2241/effect.glow"];

    private static readonly string[] s_gradientOrder = ["PS2242/fill.gradient", "PS2242/line.dash", "PS2243/fill.gradient"];

    private static readonly string[] s_shuffledOrder = ["PS2240/text.level", "PS2241/effect.glow", "PS2243/line.dash"];

    private static readonly string[] s_kindNames = ["Dropped", "Approximated", "Flattened", "Rasterized", "Linked", "Clamped"];

    private static readonly string[] s_severityNames = ["Info", "Minor", "Major", "DataLoss"];

    private static readonly string[] s_policyNames = ["ApproximateAndReport", "DropAndReport", "Fail"];

    private static readonly string[] s_sampleCodes = ["PS2240", "PS2241", "PS2241"];

    private static readonly string[] s_sampleFeatures = ["text.level", "effect.bevel", "effect.glow"];

    private static readonly string[] s_bevelArguments = ["feature=effect.bevel", "kind=approximated", "action=flat"];

    private static readonly string[] s_effectCodes = ["PS2241", "PS2241"];

    private static ElementRef Ref(string text)
    {
        return ElementRef.Parse(text);
    }

    private static ConversionLoss Loss(
        string code,
        string feature,
        ConversionLossKind kind = ConversionLossKind.Dropped,
        LossSeverity severity = LossSeverity.Major,
        string? target = null,
        int occurrences = 1,
        string action = "omitted")
    {
        return new ConversionLoss(code, kind, severity, feature, target is null ? null : Ref(target), occurrences, action);
    }

    // Four raw losses, given out of order: the two effect.glow entries merge, so three entries remain.
    private static ConversionReport Sample()
    {
        return new ConversionReport(
            DocumentFormat.Pptx,
            DocumentFormat.Ppt,
            [
                Loss("PS2241", "effect.glow", ConversionLossKind.Dropped, LossSeverity.Major, "slide:257"),
                Loss("PS2241", "effect.glow", ConversionLossKind.Dropped, LossSeverity.Minor, "slide:256", 2, "ignored later"),
                Loss("PS2240", "text.level", ConversionLossKind.Clamped, LossSeverity.Info, null, 3, "written as level 5"),
                Loss("PS2241", "effect.bevel", ConversionLossKind.Approximated, LossSeverity.Major, "slide:256", 1, "flat"),
            ]);
    }

    private static string[] Pairs(ConversionReport report)
    {
        return [.. report.Losses.Select(static loss => loss.Code + "/" + loss.Feature)];
    }

    // ---- Aggregation ----

    [TestMethod]
    public void Constructor_SamePair_BecomesOneEntryWithSummedOccurrencesAndFirstTarget()
    {
        ConversionReport report = Sample();

        CollectionAssert.AreEqual(s_sampleOrder, Pairs(report));
        ConversionLoss glow = report.Losses[2];
        Assert.AreEqual(3, glow.Occurrences);
        Assert.AreEqual(Ref("slide:257"), glow.Target);
        Assert.AreEqual("omitted", glow.Action);
        Assert.AreEqual(ConversionLossKind.Dropped, glow.Kind);
    }

    [TestMethod]
    public void Constructor_SamePairWithDifferentSeverities_KeepsTheHighest()
    {
        var report = new ConversionReport(
            DocumentFormat.Pptx,
            DocumentFormat.Ppt,
            [
                Loss("PS2250", "text.highlight", severity: LossSeverity.Minor),
                Loss("PS2250", "text.highlight", severity: LossSeverity.DataLoss),
                Loss("PS2250", "text.highlight", severity: LossSeverity.Info),
            ]);

        Assert.AreEqual(LossSeverity.DataLoss, report.Losses.Single().Severity);
        Assert.AreEqual(3, report.Losses.Single().Occurrences);
    }

    [TestMethod]
    public void Constructor_FirstLossWithoutTarget_TakesTheFirstTargetThatIsGiven()
    {
        var report = new ConversionReport(
            DocumentFormat.Pptx,
            DocumentFormat.Ppt,
            [
                Loss("PS2245", "chart"),
                Loss("PS2245", "chart", target: "slide:258"),
                Loss("PS2245", "chart", target: "slide:259"),
            ]);

        Assert.AreEqual(Ref("slide:258"), report.Losses.Single().Target);
    }

    [TestMethod]
    public void Constructor_SameFeatureUnderTwoCodes_StaysTwoEntries()
    {
        var report = new ConversionReport(
            DocumentFormat.Pptx,
            DocumentFormat.Ppt,
            [Loss("PS2242", "fill.gradient"), Loss("PS2243", "fill.gradient"), Loss("PS2242", "line.dash")]);

        CollectionAssert.AreEqual(s_gradientOrder, Pairs(report));
    }

    [TestMethod]
    public void Constructor_AnyInputOrder_GivesTheSameReportAndJson()
    {
        ConversionLoss[] losses =
        [
            Loss("PS2243", "line.dash", occurrences: 2),
            Loss("PS2240", "text.level"),
            Loss("PS2243", "line.dash", occurrences: 5),
            Loss("PS2241", "effect.glow"),
        ];
        ConversionLoss[] reversed = [.. Enumerable.Reverse(losses)];

        var forward = new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, losses);
        var backward = new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, reversed);

        CollectionAssert.AreEqual(s_shuffledOrder, Pairs(forward));
        Assert.AreEqual(forward.ToJson(), backward.ToJson());
        Assert.AreEqual(7, forward.Losses[2].Occurrences);
    }

    [TestMethod]
    public void Constructor_OccurrencesPastIntMax_Saturate()
    {
        var report = new ConversionReport(
            DocumentFormat.Pptx,
            DocumentFormat.Ppt,
            [Loss("PS2241", "effect.glow", occurrences: int.MaxValue - 1), Loss("PS2241", "effect.glow", occurrences: 5)]);

        Assert.AreEqual(int.MaxValue, report.Losses.Single().Occurrences);
        Assert.AreEqual(int.MaxValue, report.Count(ConversionLossKind.Dropped));
    }

    [TestMethod]
    public void Constructor_CopiesTheList()
    {
        List<ConversionLoss> losses = [Loss("PS2241", "effect.glow")];
        var report = new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, losses);

        losses.Add(Loss("PS2242", "fill.gradient"));

        Assert.HasCount(1, report.Losses);
    }

    [TestMethod]
    public void Constructor_NoLosses_IsAnEmptyReport()
    {
        var report = new ConversionReport(DocumentFormat.Ppt, DocumentFormat.Unknown, []);

        Assert.IsEmpty(report.Losses);
        Assert.AreEqual(0, report.Count(ConversionLossKind.Dropped));
        Assert.AreEqual("""{"sourceFormat":"ppt","targetFormat":"unknown","losses":[]}""", report.ToJson());
    }

    [TestMethod]
    public void Constructor_BadArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, [null!]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ConversionReport((DocumentFormat)9999, DocumentFormat.Ppt, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ConversionReport(DocumentFormat.Pptx, (DocumentFormat)(-1), []));
    }

    [TestMethod]
    public void Count_Kind_SumsTheOccurrencesOfThatKind()
    {
        ConversionReport report = Sample();

        Assert.AreEqual(3, report.Count(ConversionLossKind.Dropped));
        Assert.AreEqual(1, report.Count(ConversionLossKind.Approximated));
        Assert.AreEqual(3, report.Count(ConversionLossKind.Clamped));
        Assert.AreEqual(0, report.Count(ConversionLossKind.Rasterized));
    }

    [TestMethod]
    public void Builder_AddsLossesAndBuildsTheAggregatedReport()
    {
        var builder = new ConversionReportBuilder();

        builder.Add("PS2245", ConversionLossKind.Rasterized, LossSeverity.Major, "chart", Ref("slide:256"), "written as a picture");
        builder.Add(Loss("PS2245", "chart", ConversionLossKind.Rasterized, LossSeverity.Major, "slide:257", 1, "written as a picture"));
        builder.Add("PS2245", ConversionLossKind.Rasterized, LossSeverity.Major, "chart", null, "written as a picture", occurrences: 3);

        ConversionReport report = builder.Build(DocumentFormat.Pptx, DocumentFormat.Ppt);

        Assert.AreEqual(3, builder.Count);
        ConversionLoss chart = report.Losses.Single();
        Assert.AreEqual(5, chart.Occurrences);
        Assert.AreEqual(Ref("slide:256"), chart.Target);
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Add(null!));
    }

    // ---- The loss ----

    [TestMethod]
    public void Loss_Members_AreExposedAsGiven()
    {
        ConversionLoss loss = Loss("PS2251", "geometry.preset", ConversionLossKind.Flattened, LossSeverity.Info, "slide:300", 4, "custom geometry");

        Assert.AreEqual("PS2251", loss.Code);
        Assert.AreEqual(ConversionLossKind.Flattened, loss.Kind);
        Assert.AreEqual(LossSeverity.Info, loss.Severity);
        Assert.AreEqual("geometry.preset", loss.Feature);
        Assert.AreEqual(Ref("slide:300"), loss.Target);
        Assert.AreEqual(4, loss.Occurrences);
        Assert.AreEqual("custom geometry", loss.Action);
    }

    [TestMethod]
    public void Loss_EqualMembers_AreEqual()
    {
        Assert.AreEqual(Loss("PS2241", "effect.glow", target: "slide:256"), Loss("PS2241", "effect.glow", target: "slide:256"));
        Assert.AreNotEqual(Loss("PS2241", "effect.glow"), Loss("PS2241", "effect.bevel"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("ps2241")]
    [DataRow("PS224")]
    [DataRow("PSA2201")]
    [DataRow("PSL2201")]
    [DataRow("2241")]
    public void Loss_CodeThatIsNotADiagnosticCode_Throws(string code)
    {
        Assert.ThrowsExactly<ArgumentException>(() => Loss(code, "effect.glow"));
        Assert.ThrowsExactly<ArgumentException>(() => Loss("PS2241", "effect.glow") with { Code = code });
    }

    [TestMethod]
    public void Loss_BadMembers_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Loss(null!, "effect.glow"));
        Assert.ThrowsExactly<ArgumentNullException>(() => Loss("PS2241", null!));
        Assert.ThrowsExactly<ArgumentException>(() => Loss("PS2241", string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => Loss("PS2241", "effect.glow", action: null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Loss("PS2241", "effect.glow", occurrences: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Loss("PS2241", "effect.glow", occurrences: -3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Loss("PS2241", "effect.glow", kind: (ConversionLossKind)6));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Loss("PS2241", "effect.glow", severity: (LossSeverity)(-1)));
    }

    [TestMethod]
    public void Enumerations_HaveTheMembersOfTheSpecification()
    {
        // Spec 22 section 3.3: Dropped, Approximated, Flattened, Rasterized, Linked, Clamped; Info, Minor, Major, DataLoss;
        // ApproximateAndReport, DropAndReport, Fail.
        CollectionAssert.AreEqual(
            s_kindNames,
            Enum.GetNames<ConversionLossKind>());
        CollectionAssert.AreEqual(s_severityNames, Enum.GetNames<LossSeverity>());
        CollectionAssert.AreEqual(s_policyNames, Enum.GetNames<ConversionLossPolicy>());
    }

    // ---- JSON ----

    [TestMethod]
    public void ToJson_Report_IsTheContractText()
    {
        Assert.AreEqual(ExpectedJson, Sample().ToJson());
    }

    [TestMethod]
    public void ToJson_Twice_GivesTheSameText()
    {
        Assert.AreEqual(Sample().ToJson(), Sample().ToJson());
    }

    [TestMethod]
    [DataRow(ConversionLossKind.Dropped, "dropped")]
    [DataRow(ConversionLossKind.Approximated, "approximated")]
    [DataRow(ConversionLossKind.Flattened, "flattened")]
    [DataRow(ConversionLossKind.Rasterized, "rasterized")]
    [DataRow(ConversionLossKind.Linked, "linked")]
    [DataRow(ConversionLossKind.Clamped, "clamped")]
    public void ToJson_Kind_IsItsCamelCaseToken(ConversionLossKind kind, string token)
    {
        var report = new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, [Loss("PS2241", "effect.glow", kind)]);

        string json = report.ToJson();

        StringAssert.Contains(json, "\"kind\":\"" + token + "\"", StringComparison.Ordinal);
        Assert.AreEqual(kind, ConversionReport.FromJson(json).Losses.Single().Kind);
    }

    [TestMethod]
    [DataRow(LossSeverity.Info, "info")]
    [DataRow(LossSeverity.Minor, "minor")]
    [DataRow(LossSeverity.Major, "major")]
    [DataRow(LossSeverity.DataLoss, "dataLoss")]
    public void ToJson_Severity_IsItsCamelCaseToken(LossSeverity severity, string token)
    {
        var report = new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, [Loss("PS2241", "effect.glow", severity: severity)]);

        string json = report.ToJson();

        StringAssert.Contains(json, "\"severity\":\"" + token + "\"", StringComparison.Ordinal);
        Assert.AreEqual(severity, ConversionReport.FromJson(json).Losses.Single().Severity);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Unknown, "ppt", "unknown")]
    [DataRow(DocumentFormat.Odp, DocumentFormat.Pptx, "odp", "pptx")]
    [DataRow(DocumentFormat.Pptx, DocumentFormat.Pot, "pptx", "pot")]
    public void ToJson_Formats_AreTheirCamelCaseNames(DocumentFormat source, DocumentFormat target, string sourceToken, string targetToken)
    {
        string json = new ConversionReport(source, target, []).ToJson();

        Assert.AreEqual("{\"sourceFormat\":\"" + sourceToken + "\",\"targetFormat\":\"" + targetToken + "\",\"losses\":[]}", json);
    }

    [TestMethod]
    public void FromJson_ToJsonText_ReturnsAnEqualReport()
    {
        ConversionReport original = Sample();

        var read = ConversionReport.FromJson(original.ToJson());

        Assert.AreEqual(original.SourceFormat, read.SourceFormat);
        Assert.AreEqual(original.TargetFormat, read.TargetFormat);
        CollectionAssert.AreEqual(original.Losses.ToArray(), read.Losses.ToArray());
        Assert.AreEqual(ExpectedJson, read.ToJson());
    }

    [TestMethod]
    public void FromJson_NullText_ThrowsArgumentNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ConversionReport.FromJson(null!));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("null")]
    [DataRow("{")]
    [DataRow("""{"sourceFormat":"ppt","losses":[]}""")]
    [DataRow("""{"sourceFormat":"docx","targetFormat":"ppt","losses":[]}""")]
    [DataRow("""{"sourceFormat":"ppt","targetFormat":"pptx","losses":[null]}""")]
    [DataRow("""{"sourceFormat":"ppt","targetFormat":"pptx","losses":[{"code":"PS2241","kind":"dropped","severity":"major","feature":"x","target":null,"occurrences":0,"action":"omitted"}]}""")]
    [DataRow("""{"sourceFormat":"ppt","targetFormat":"pptx","losses":[{"code":"PSA2201","kind":"dropped","severity":"major","feature":"x","target":null,"occurrences":1,"action":"omitted"}]}""")]
    [DataRow("""{"sourceFormat":"ppt","targetFormat":"pptx","losses":[{"code":"PS2241","kind":"deleted","severity":"major","feature":"x","target":null,"occurrences":1,"action":"omitted"}]}""")]
    [DataRow("""{"sourceFormat":"ppt","targetFormat":"pptx","losses":[{"code":"PS2241","kind":"dropped","severity":"major","feature":"x","target":"not a ref","occurrences":1,"action":"omitted"}]}""")]
    [DataRow("""{"sourceFormat":"ppt","targetFormat":"pptx","losses":[{"code":"PS2241","kind":"dropped","severity":"major","feature":"x","target":null,"occurrences":1}]}""")]
    public void FromJson_TextThatIsNotAReport_ThrowsJsonException(string text)
    {
        Assert.ThrowsExactly<JsonException>(() => ConversionReport.FromJson(text));
    }

    [TestMethod]
    public void Schema_IsExportableAndNamesTheMembersInOrder()
    {
        JsonNode schema = JsonSchemaExporter.GetJsonSchemaAsNode(ConversionReportJsonContext.Default.ConversionReport);

        var properties = (JsonObject)schema["properties"]!;
        CollectionAssert.AreEqual(s_reportKeys, properties.Select(static pair => pair.Key).ToArray());
        var lossProperties = (JsonObject)properties["losses"]!["items"]!["properties"]!;
        CollectionAssert.AreEqual(s_lossKeys, lossProperties.Select(static pair => pair.Key).ToArray());
        Assert.AreEqual(6, ((JsonArray)lossProperties["kind"]!["enum"]!).Count);
        Assert.AreEqual(4, ((JsonArray)lossProperties["severity"]!["enum"]!).Count);
    }

    [TestMethod]
    public void Json_OfASample_HasEveryKeyOfTheSchemaOnEveryObject()
    {
        JsonNode schema = JsonSchemaExporter.GetJsonSchemaAsNode(ConversionReportJsonContext.Default.ConversionReport);
        string[] schemaLossKeys = [.. ((JsonObject)schema["properties"]!["losses"]!["items"]!["properties"]!).Select(static pair => pair.Key)];
        JsonNode document = JsonNode.Parse(Sample().ToJson())!;

        CollectionAssert.AreEqual(s_reportKeys, ((JsonObject)document).Select(static pair => pair.Key).ToArray());
        foreach (JsonNode? loss in (JsonArray)document["losses"]!)
        {
            CollectionAssert.AreEqual(schemaLossKeys, ((JsonObject)loss!).Select(static pair => pair.Key).ToArray());
        }
    }

    [TestMethod]
    public void Schema_SameContext_GivesTheSameSchemaText()
    {
        string first = JsonSchemaExporter.GetJsonSchemaAsNode(ConversionReportJsonContext.Default.ConversionReport).ToJsonString();
        string second = JsonSchemaExporter.GetJsonSchemaAsNode(ConversionReportJsonContext.Default.ConversionReport).ToJsonString();

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Json_HoldsNoPathOrUserName()
    {
        string text = JsonSchemaExporter.GetJsonSchemaAsNode(ConversionReportJsonContext.Default.ConversionReport).ToJsonString();

        foreach (string forbidden in new[] { "path", "file", "user", "uri", "url" })
        {
            Assert.DoesNotContain("\"" + forbidden, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- Diagnostics ----

    [TestMethod]
    public void ReportDiagnostics_RepeatedPair_IsReportedOnceWithItsOccurrencesAndFirstTarget()
    {
        var builder = new ConversionReportBuilder();
        for (int i = 0; i < 5; i++)
        {
            builder.Add("PS2241", ConversionLossKind.Dropped, LossSeverity.Major, "effect.glow", Ref("slide:" + (256 + i)), "omitted");
        }

        builder.Add("PS2241", ConversionLossKind.Dropped, LossSeverity.Major, "effect.softEdge", Ref("slide:300"), "omitted");
        var sink = new CollectingDiagnosticsSink();

        builder.Build(DocumentFormat.Pptx, DocumentFormat.Ppt).ReportDiagnostics(new DiagnosticsReporter(sink));

        Assert.AreEqual(2, sink.Count);
        Diagnostic glow = sink.Diagnostics[0];
        Diagnostic softEdge = sink.Diagnostics[1];
        Assert.AreEqual("PS2241", glow.Code.Value);
        Assert.AreEqual(5, glow.Occurrences);
        Assert.AreEqual("slide:256", glow.ElementRef);
        Assert.AreEqual(1, softEdge.Occurrences);
        Assert.AreEqual("slide:300", softEdge.ElementRef);
    }

    [TestMethod]
    public void ReportDiagnostics_OneDiagnosticPerCodeAndFeaturePair()
    {
        var sink = new CollectingDiagnosticsSink();

        Sample().ReportDiagnostics(new DiagnosticsReporter(sink));

        CollectionAssert.AreEqual(
            s_sampleCodes,
            sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).ToArray());
        CollectionAssert.AreEqual(
            s_sampleFeatures,
            sink.Diagnostics.Select(static diagnostic => diagnostic.Arguments.Single(static a => a.Key == "feature").Value).ToArray());
    }

    [TestMethod]
    public void ReportDiagnostics_SameReporterTwice_StillReportsEachPairOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        Sample().ReportDiagnostics(reporter);
        Sample().ReportDiagnostics(reporter);

        Assert.AreEqual(3, sink.Count);
    }

    [TestMethod]
    public void ReportDiagnostics_RegisteredCode_UsesTheSeverityCategoryAndMessageOfTheRegistry()
    {
        var sink = new CollectingDiagnosticsSink();

        Sample().ReportDiagnostics(new DiagnosticsReporter(sink));

        // PS2240 is an info and PS2241 a warning in eng/diagnostics/registry.json, with the messages of the spec 22 table.
        Diagnostic clamped = sink.Diagnostics[0];
        Assert.AreEqual(DiagnosticSeverity.Info, clamped.Severity);
        Assert.AreEqual(DiagnosticCategory.MinorFormattingLoss, clamped.Category);
        Assert.AreEqual("Value clamped to the binary range (levels, sizes).", clamped.Message);
        Assert.IsNull(clamped.ElementRef);
        Diagnostic effect = sink.Diagnostics[1];
        Assert.AreEqual(DiagnosticSeverity.Warning, effect.Severity);
        Assert.AreEqual(DiagnosticCategory.DataLoss, effect.Category);
        Assert.AreEqual("Shape effect dropped or approximated.", effect.Message);
    }

    [TestMethod]
    public void ReportDiagnostics_Arguments_NameFeatureKindAndAction()
    {
        var sink = new CollectingDiagnosticsSink();

        Sample().ReportDiagnostics(new DiagnosticsReporter(sink));

        Diagnostic bevel = sink.Diagnostics[1];
        CollectionAssert.AreEqual(
            s_bevelArguments,
            bevel.Arguments.Select(static a => a.Key + "=" + a.Value).ToArray());
    }

    [TestMethod]
    [DataRow(LossSeverity.Info, DiagnosticSeverity.Info, DiagnosticCategory.MinorFormattingLoss)]
    [DataRow(LossSeverity.Minor, DiagnosticSeverity.Warning, DiagnosticCategory.MinorFormattingLoss)]
    [DataRow(LossSeverity.Major, DiagnosticSeverity.Warning, DiagnosticCategory.DataLoss)]
    [DataRow(LossSeverity.DataLoss, DiagnosticSeverity.Warning, DiagnosticCategory.DataLoss)]
    public void ReportDiagnostics_UnregisteredCode_FallsBackToTheLossSeverity(LossSeverity severity, DiagnosticSeverity expected, DiagnosticCategory category)
    {
        var sink = new CollectingDiagnosticsSink();
        var report = new ConversionReport(
            DocumentFormat.Odp,
            DocumentFormat.Ppt,
            [Loss("PS2299", "future.feature", severity: severity, action: "written plain")]);

        report.ReportDiagnostics(new DiagnosticsReporter(sink));

        Diagnostic only = sink.Diagnostics.Single();
        Assert.AreEqual(expected, only.Severity);
        Assert.AreEqual(category, only.Category);
        Assert.AreEqual("future.feature: written plain", only.Message);
    }

    [TestMethod]
    public void ReportDiagnostics_NullReporter_DoesNothing()
    {
        Sample().ReportDiagnostics(null);
    }

    [TestMethod]
    public void ReportDiagnostics_SuppressedCode_IsNotDelivered()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, suppressed: [DiagnosticCode.Parse("PS2240")]);

        Sample().ReportDiagnostics(reporter);

        CollectionAssert.AreEqual(
            s_effectCodes,
            sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).ToArray());
    }

    // ---- The collector and the options ----

    [TestMethod]
    public void Collector_NewCollector_HasNoReport()
    {
        Assert.IsNull(new ConversionReportCollector().Report);
    }

    [TestMethod]
    public void Collector_Deliver_StoresTheLatestReport()
    {
        var collector = new ConversionReportCollector();
        ConversionReport first = Sample();
        var second = new ConversionReport(DocumentFormat.Pptx, DocumentFormat.Ppt, []);

        collector.Deliver(first);
        Assert.AreSame(first, collector.Report);
        collector.Deliver(second);

        Assert.AreSame(second, collector.Report);
        Assert.ThrowsExactly<ArgumentNullException>(() => collector.Deliver(null!));
    }

    [TestMethod]
    public void SaveOptions_Defaults_ApproximateAndHaveNoCollector()
    {
        var options = new PptSaveOptions();

        Assert.AreEqual(ConversionLossPolicy.ApproximateAndReport, options.LossPolicy);
        Assert.IsNull(options.ReportCollector);
        options.Validate();
    }

    [TestMethod]
    public void SaveOptions_Collector_IsSharedByCopies()
    {
        var collector = new ConversionReportCollector();
        PptSaveOptions options = new PptSaveOptions { ReportCollector = collector } with { LossPolicy = ConversionLossPolicy.DropAndReport };

        Assert.AreSame(collector, options.ReportCollector);
        Assert.AreEqual(ConversionLossPolicy.DropAndReport, options.LossPolicy);
        options.Validate();
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    [DataRow(int.MaxValue)]
    public void SaveOptions_UndefinedLossPolicy_FailsValidation(int value)
    {
        var options = new PptSaveOptions { LossPolicy = (ConversionLossPolicy)value };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("LossPolicy", exception.ParamName);
    }
}
