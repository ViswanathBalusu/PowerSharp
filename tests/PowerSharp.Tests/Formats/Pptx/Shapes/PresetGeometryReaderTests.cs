// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the reader of <c>a:prstGeom</c> (T09.05.01, SR-SHP-050, SR-SHP-051): every token of the schema, declared and absent adjust value lists, formulas that are not <c>val</c>, faulty guides, what is
/// preserved, and the side table. The 187 tokens are those of the root of the ECMA-376 attachment <c>presetShapeDefinitions.xml</c>, read here with <see cref="XDocument"/> and not taken from the token table
/// under test; the other expected values are written out from ECMA-376 Part 1 (section 20.1.9.18 and the definitions of <c>roundRect</c> and <c>rect</c>) and spec 09 sections 3.5 and 6.5.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-050")]
[Requirement("SR-SHP-051")]
public sealed class PresetGeometryReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private sealed class Run
    {
        public required PresetGeometryRead Read { get; init; }

        public PresetGeometry Geometry => Read.Geometry;

        public required string[] Codes { get; init; }

        public required GroupShape Node { get; init; }
    }

    private static Run Read(string prstGeom, bool withRecorder = false, long? maxGuides = null)
    {
        string xml = "<p:spPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\">" + prstGeom + "</p:spPr>";
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = maxGuides is { } max ? ResourceLimits.Server with { MaxGeometryGuides = max } : ResourceLimits.Server;
        var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var node = new GroupShape();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        while (reader.Read() && !PresetGeometryReader.IsPresetGeometry(reader))
        {
        }

        PresetGeometryRead read = PresetGeometryReader.Read(context, reader, withRecorder ? recorder : null);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return new Run
        {
            Read = read,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
            Node = node,
        };
    }

    private static Length Emu(long value)
    {
        return new Length(value);
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        Assert.AreEqual(string.Join("|", expected), string.Join("|", actual));
    }

    private static void AssertNoDiagnostics(string[] codes)
    {
        Assert.AreEqual(string.Empty, string.Join(", ", codes), "No diagnostic is expected.");
    }

    // ---- the token table ----

    [TestMethod]
    public void Read_EveryTokenOfTheSchema_MapsToItsPresetWithoutAdjustments()
    {
        var document = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml"));
        // The attachment defines upDownArrow twice and has no definition of upArrow (errata that tools/GeometryGen documents), so the names are the distinct ones plus upArrow.
        string[] tokens = [.. document.Root!.Elements().Select(static e => e.Name.LocalName).Append("upArrow").Distinct(StringComparer.Ordinal)];
        Assert.HasCount(187, tokens, "ST_ShapeType has 187 tokens.");

        var seen = new HashSet<PresetShape>();
        foreach (string token in tokens)
        {
            Run run = Read("<a:prstGeom prst=\"" + token + "\"><a:avLst/></a:prstGeom>");

            Assert.AreNotEqual(PresetShape.Unknown, run.Geometry.Preset, token);
            Assert.IsNull(run.Geometry.RawToken, token);
            Assert.IsEmpty(run.Geometry.Adjustments, token);
            Assert.AreEqual(token, PresetShapeTokens.ToToken(run.Geometry.Preset), token);
            Assert.IsTrue(seen.Add(run.Geometry.Preset), token + " maps to a preset that another token already gave.");
            AssertNoDiagnostics(run.Codes);
        }

        Assert.HasCount(187, seen);
    }

    [TestMethod]
    [DataRow("rect", PresetShape.Rectangle)]
    [DataRow("roundRect", PresetShape.RoundRectangle)]
    [DataRow("ellipse", PresetShape.Ellipse)]
    [DataRow("line", PresetShape.Line)]
    [DataRow("chartPlus", PresetShape.ChartPlus)]
    public void Read_NamedTokens_MapToTheirMembers(string token, PresetShape expected)
    {
        Run run = Read("<a:prstGeom prst=\"" + token + "\"/>");

        Assert.AreEqual(expected, run.Geometry.Preset);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    [DataRow("RoundRect")]
    [DataRow("roundrect")]
    [DataRow(" rect")]
    public void Read_TokensAreCaseAndSpaceSensitive_SoOthersAreUnknown(string token)
    {
        Run run = Read("<a:prstGeom prst=\"" + token + "\"/>");

        Assert.AreEqual(PresetShape.Unknown, run.Geometry.Preset);
        Assert.AreEqual(token, run.Geometry.RawToken);
        AssertSequence(run.Codes, "PS0906");
    }

    [TestMethod]
    public void Read_UnknownToken_KeepsTheRawTokenAndReportsPs0906()
    {
        Run run = Read("<a:prstGeom prst=\"futureShape\"><a:avLst><a:gd name=\"adj\" fmla=\"val 7\"/></a:avLst></a:prstGeom>");

        Assert.AreEqual(PresetShape.Unknown, run.Geometry.Preset);
        Assert.AreEqual("futureShape", run.Geometry.RawToken);
        Assert.AreEqual(new GeometryGuide("adj", new GuideFormula(GuideOperator.Value, GeometryValue.Of(7))), run.Geometry.Adjustments.Single());
        AssertSequence(run.Codes, "PS0906");
    }

    [TestMethod]
    public void Read_EmptyToken_IsUnknownWithAnEmptyRawToken()
    {
        Run run = Read("<a:prstGeom prst=\"\"/>");

        Assert.AreEqual(PresetShape.Unknown, run.Geometry.Preset);
        Assert.AreEqual(string.Empty, run.Geometry.RawToken);
        AssertSequence(run.Codes, "PS0906");
    }

    [TestMethod]
    public void Read_MissingToken_ReportsPs0410AndReadsARectangle()
    {
        Run run = Read("<a:prstGeom/>");

        Assert.AreEqual(PresetShape.Rectangle, run.Geometry.Preset);
        Assert.IsNull(run.Geometry.RawToken);
        AssertSequence(run.Codes, "PS0410");
    }

    // ---- adjust values ----

    [TestMethod]
    public void Read_WithoutAvLst_DeclaresNothingSoTheDefaultsApply()
    {
        Run run = Read("<a:prstGeom prst=\"roundRect\"/>");

        Assert.IsEmpty(run.Geometry.Adjustments);

        // roundRect: <gd name="adj" fmla="val 16667"/> in ECMA-376 presetShapeDefinitions.xml.
        Assert.AreEqual(16_667L, run.Geometry.GetAdjustment("adj"));
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void Read_EmptyAvLst_DeclaresNothing()
    {
        Run run = Read("<a:prstGeom prst=\"roundRect\"><a:avLst/></a:prstGeom>");

        Assert.IsEmpty(run.Geometry.Adjustments);
        Assert.AreEqual(16_667L, run.Geometry.GetAdjustment("adj"));
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void Read_DeclaredValue_OverridesTheDefault()
    {
        Run run = Read("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 25000\"/></a:avLst></a:prstGeom>");

        GeometryGuide guide = run.Geometry.Adjustments.Single();
        Assert.AreEqual("adj", guide.Name);
        Assert.AreEqual(GuideOperator.Value, guide.Formula.Operator);
        Assert.AreEqual(GeometryValue.Of(25_000), guide.Formula.A);
        Assert.AreEqual(25_000L, run.Geometry.GetAdjustment("adj"));
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void Read_SeveralValues_AreDeclaredInFileOrderIncludingRepeatedAndUnknownNames()
    {
        Run run = Read(
            "<a:prstGeom prst=\"round2SameRect\"><a:avLst><a:gd name=\"adj2\" fmla=\"val -5\"/><a:gd name=\"adj1\" fmla=\"val 10\"/><a:gd name=\"adj1\" fmla=\"val 20\"/><a:gd name=\"extra\" fmla=\"val 1\"/></a:avLst></a:prstGeom>");

        string[] names = [.. run.Geometry.Adjustments.Select(static g => g.Name)];
        AssertSequence(names, "adj2", "adj1", "adj1", "extra");
        Assert.AreEqual(-5L, run.Geometry.GetAdjustment("adj2"), "A value outside the range of the handle is kept as declared (FR-SHP-084).");
        Assert.AreEqual(20L, run.Geometry.GetAdjustment("adj1"), "The last declaration of a name wins (FR-SHP-083).");
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void Read_FormulaThatIsNotVal_IsKeptVerbatimAndEvaluatedWithBuiltIns()
    {
        // Extra spaces on purpose: the text of the file is what a rewrite of an unchanged formula writes.
        Run run = Read("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"*/  ss   1 4\"/></a:avLst></a:prstGeom>");

        GeometryGuide guide = run.Geometry.Adjustments.Single();
        Assert.AreEqual(GuideOperator.MultiplyDivide, guide.Formula.Operator);
        Assert.AreEqual("*/  ss   1 4", guide.Formula.Text);

        // ss is the shorter side: 400 of 1000 x 400, so ss * 1 / 4 = 100.
        AdjustmentInfo info = run.Geometry.DescribeAdjustments(Emu(1_000), Emu(400)).Single(static i => i.Name == "adj");
        Assert.AreEqual(100L, info.Value);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void Read_FormulaWithSeveralBuiltIns_EvaluatesWithTheSizeOfTheShape()
    {
        // +- w 0 h = w + 0 - h = 1000 - 400.
        Run run = Read("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"+- w 0 h\"/></a:avLst></a:prstGeom>");

        Assert.AreEqual(600L, run.Geometry.DescribeAdjustments(Emu(1_000), Emu(400)).Single(static i => i.Name == "adj").Value);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void Read_FormulaThatRefersToAnotherGuide_IsKeptReportedAndEvaluatesToZero()
    {
        Run run = Read("<a:prstGeom prst=\"round2SameRect\"><a:avLst><a:gd name=\"adj1\" fmla=\"*/ adj2 1 2\"/></a:avLst></a:prstGeom>");

        Assert.AreEqual("*/ adj2 1 2", run.Geometry.Adjustments.Single().Formula.Text);
        Assert.AreEqual(0L, run.Geometry.DescribeAdjustments(Emu(1_000), Emu(400)).Single(static i => i.Name == "adj1").Value);
        AssertSequence(run.Codes, "PS0907");
    }

    [TestMethod]
    [DataRow("sqrt")]
    [DataRow("val")]
    [DataRow("val 1 2")]
    [DataRow("*/ w 1")]
    [DataRow("+- w 1 2 3")]
    [DataRow("val 99999999999999999")]
    [DataRow("pow w 2")]
    [DataRow("")]
    public void Read_FormulaThatDoesNotParse_IsReportedAndNotDeclared(string formula)
    {
        Run run = Read("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"" + formula + "\"/></a:avLst></a:prstGeom>");

        Assert.IsEmpty(run.Geometry.Adjustments);
        Assert.AreEqual(16_667L, run.Geometry.GetAdjustment("adj"), "The adjust value has its default.");
        AssertSequence(run.Codes, "PS0907");
    }

    [TestMethod]
    public void Read_FaultyGuideBetweenGoodOnes_LeavesTheGoodOnesDeclared()
    {
        Run run = Read(
            "<a:prstGeom prst=\"round2SameRect\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 1\"/><a:gd name=\"adj2\" fmla=\"bogus 1\"/><a:gd fmla=\"val 3\"/><a:gd name=\"x\"/><a:gd name=\"\" fmla=\"val 5\"/><a:gd name=\"adj2\" fmla=\"val 2\"/></a:avLst></a:prstGeom>");

        string[] formulas = [.. run.Geometry.Adjustments.Select(static g => g.Name + "=" + g.Formula.Text)];
        AssertSequence(formulas, "adj1=val 1", "adj2=val 2");
        Assert.AreEqual(4, run.Codes.Count(static c => c == "PS0907"), "Four faulty guides: a bad formula, no name, no formula, an empty name.");
        Assert.AreEqual(4, run.Codes.Length);
    }

    [TestMethod]
    public void Read_MoreGuidesThanTheLimit_DeclaresTheLimitReportsOnceAndKeepsTheRest()
    {
        Run run = Read(
            "<a:prstGeom prst=\"round2SameRect\"><a:avLst><a:gd name=\"a1\" fmla=\"val 1\"/><a:gd name=\"a2\" fmla=\"val 2\"/><a:gd name=\"a3\" fmla=\"val 3\"/><a:gd name=\"a4\" fmla=\"val 4\"/></a:avLst></a:prstGeom>",
            withRecorder: true,
            maxGuides: 2);

        AssertSequence(run.Geometry.Adjustments.Select(static g => g.Name).ToArray(), "a1", "a2");
        Assert.AreEqual(1, run.Codes.Count(static c => c == "PS0907"), "The limit is reported once.");
        Assert.AreEqual(2, run.Read.AdjustmentListPreserved.Length, "The two guides beyond the limit are preserved.");
        Assert.AreEqual("a3", (string?)XElement.Parse(run.Read.AdjustmentListPreserved[0].Text!).Attribute("name"));
    }

    // ---- structure ----

    [TestMethod]
    public void Read_FirstAvLstWins_AndTheReaderEndsOnTheEndTag()
    {
        Run run = Read(
            "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"/></a:avLst><a:avLst><a:gd name=\"adj\" fmla=\"val 2\"/></a:avLst></a:prstGeom>",
            withRecorder: true);

        Assert.AreEqual(1L, run.Geometry.GetAdjustment("adj"));
        PreservedPayload second = run.Read.Preserved.Single();
        Assert.AreEqual("avLst", second.LocalName, "A second list is not part of CT_PresetGeometry2D: it is kept.");
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), second.Anchor);
        Assert.IsEmpty(run.Read.AdjustmentListPreserved);
    }

    [TestMethod]
    public void IsPresetGeometry_OnlyMatchesPrstGeomOfDrawingMl()
    {
        string xml = "<p:spPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\"><a:custGeom/><p:prstGeom prst=\"rect\"/><a:prstGeom prst=\"rect\"/></p:spPr>";
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);

        var matches = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                matches.Add(reader.Prefix + ":" + reader.LocalName + "=" + PresetGeometryReader.IsPresetGeometry(reader));
            }
        }

        AssertSequence(matches, "p:spPr=False", "a:custGeom=False", "p:prstGeom=False", "a:prstGeom=True");
    }

    // ---- preservation ----

    [TestMethod]
    public void Read_WithARecorder_KeepsUnknownAttributesAndChildrenAtTheirAnchors()
    {
        Run run = Read(
            "<a:prstGeom prst=\"roundRect\" foo=\"bar\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"/></a:avLst><f:later xmlns:f=\"urn:future\" k=\"v\"/></a:prstGeom>",
            withRecorder: true);

        PreservedPayload[] kept = [.. run.Read.Preserved];
        Assert.HasCount(2, kept);
        Assert.AreEqual(PreservedKind.Attribute, kept[0].Kind);
        Assert.AreEqual("foo", kept[0].LocalName);
        Assert.AreEqual(PreservedKind.Element, kept[1].Kind);
        Assert.AreEqual("later", kept[1].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept[1].Anchor, "One known child, a:avLst, comes before it.");
        Assert.IsEmpty(run.Read.AdjustmentListPreserved);
        Assert.AreEqual(2, run.Node.Preserved.Count, "The node that owns the geometry holds the same payloads.");
        Assert.AreEqual(PresetShape.RoundRectangle, run.Geometry.Preset);
    }

    [TestMethod]
    public void Read_WithARecorder_KeepsWhatTheListCannotHoldAmongItsGuides()
    {
        Run run = Read(
            "<a:prstGeom prst=\"round2SameRect\"><a:avLst keep=\"1\"><a:gd name=\"adj1\" fmla=\"val 1\"/><a:gd name=\"adj2\" fmla=\"nope\"/><a:other/><a:gd name=\"adj2\" fmla=\"val 2\"/></a:avLst><a:trailing/></a:prstGeom>",
            withRecorder: true);

        PreservedPayload[] list = [.. run.Read.AdjustmentListPreserved];
        Assert.HasCount(3, list);
        Assert.AreEqual(PreservedKind.Attribute, list[0].Kind);
        Assert.AreEqual("keep", list[0].LocalName);
        Assert.AreEqual("gd", list[1].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), list[1].Anchor, "One declared guide, adj1, comes before the faulty one.");
        Assert.AreEqual("other", list[2].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), list[2].Anchor, "The faulty guide is not a known child, so adj1 is still the only one before it.");

        PreservedPayload trailing = run.Read.Preserved.Single();
        Assert.AreEqual("trailing", trailing.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), trailing.Anchor);
        Assert.AreEqual(4, run.Node.Preserved.Count);
        string[] declared = [.. run.Geometry.Adjustments.Select(static g => g.Name)];
        AssertSequence(declared, "adj1", "adj2");
    }

    [TestMethod]
    public void Read_WithoutARecorder_DropsWhatItCannotHold()
    {
        Run run = Read("<a:prstGeom prst=\"roundRect\" foo=\"bar\"><a:avLst><a:gd name=\"adj\" fmla=\"nope\"/></a:avLst><a:trailing/></a:prstGeom>");

        Assert.IsTrue(run.Read.Preserved.IsEmpty);
        Assert.IsTrue(run.Read.AdjustmentListPreserved.IsEmpty);
        Assert.AreEqual(0, run.Node.Preserved.Count);
        Assert.IsEmpty(run.Geometry.Adjustments);
    }

    // ---- the side table ----

    [TestMethod]
    public void Table_KeepsWhatWasReadAndWhatWasSet()
    {
        Run run = Read("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"/></a:avLst></a:prstGeom>", withRecorder: true);
        var table = new ShapeGeometryTable();
        var shape = new GroupShape();
        var other = new GroupShape();

        Assert.IsNull(table.Get(shape));
        table.SetRead(shape, run.Read);

        Assert.AreEqual(1, table.Count);
        Assert.AreEqual(run.Geometry, table.Get(shape));
        Assert.IsTrue(table.TryGetEntry(shape, out ShapeGeometryTable.Entry? entry));
        Assert.AreEqual(run.Geometry, entry.ReadGeometry);

        PresetGeometry changed = run.Geometry.WithAdjustment("adj", 5);
        table.Set(shape, changed);
        Assert.AreEqual(changed, table.Get(shape));
        Assert.AreEqual(run.Geometry, table.TryGetEntry(shape, out entry) ? entry.ReadGeometry : null, "The geometry as read stays for the writer to compare with.");

        table.Transfer(shape, other);
        Assert.IsNull(table.Get(shape));
        Assert.AreEqual(changed, table.Get(other));

        table.Set(shape, null);
        Assert.IsNull(table.Get(shape));
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<a:prstGeom xmlns:a=\"" + A + "\" prst=\"rect\"/>")), PartName, ownsStream: true);

        Assert.ThrowsExactly<ArgumentNullException>(() => PresetGeometryReader.Read(null!, reader));
        Assert.ThrowsExactly<ArgumentNullException>(() => PresetGeometryReader.Read(context, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PresetGeometryReader.IsPresetGeometry(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ShapeGeometryTable().Get(null!));
    }
}
