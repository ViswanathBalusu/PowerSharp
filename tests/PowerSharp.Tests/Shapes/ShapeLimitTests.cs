// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// The limits of the shape chapter (spec 09 section 8, T09.17.01, FR-SHP-300 to FR-SHP-303): every limit at its value and one over, the exception or
/// diagnostic that the excess produces, and cancellation of tree reading and geometry evaluation. The expected values are the rows of the limit table of
/// section 8 and the requirements, written out here.
/// </summary>
/// <remarks>
/// The seven limits of section 8 are members of <see cref="ResourceLimits"/> under the names of the catalog: <c>MaxShapesPerTree</c> is
/// <c>MaxShapesPerSlide</c>, <c>MaxGuidesPerGeometry</c> is <c>MaxGeometryGuides</c>, <c>MaxPathsPerGeometry</c> is <c>MaxGeometryPaths</c>,
/// <c>MaxCommandsPerGeometry</c> is <c>MaxGeometryPathCommands</c>, <c>MaxConnectionSites</c> is <c>MaxGeometryConnectionSites</c> and <c>MaxHandles</c> is
/// <c>MaxGeometryHandles</c>; <c>MaxGroupDepth</c> has the same name.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-300")]
[Requirement("FR-SHP-301")]
[Requirement("FR-SHP-302")]
[Requirement("FR-SHP-303")]
public sealed class ShapeLimitTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\"";

    private static readonly Length s_size = new(1000);

    private static readonly string[] s_twoSlides = ["/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml"];

    private static readonly LimitId[] s_sevenLimits =
    [
        LimitIds.MaxShapesPerSlide,
        LimitIds.MaxGroupDepth,
        LimitIds.MaxGeometryGuides,
        LimitIds.MaxGeometryPaths,
        LimitIds.MaxGeometryPathCommands,
        LimitIds.MaxGeometryConnectionSites,
        LimitIds.MaxGeometryHandles,
    ];

    // ---- the limits and their values ----

    [TestMethod]
    public void TheSevenLimits_AreMembersOfTheLimitsOptions_WithTheDefaultsOfTheCatalog()
    {
        var limits = new ResourceLimits();

        // MaxShapesPerTree, MaxGroupDepth, MaxGuidesPerGeometry, MaxPathsPerGeometry, MaxCommandsPerGeometry, MaxConnectionSites, MaxHandles of section 8.
        Assert.AreEqual(100_000L, limits.MaxShapesPerSlide);
        Assert.AreEqual(64, limits.MaxGroupDepth, "Section 8 says 32, which is the value of the Untrusted preset; the default is the Server preset (spec 05 FR-DIA-131).");
        Assert.AreEqual(10_000L, limits.MaxGeometryGuides, "Section 8 says 4,096; the catalog of chapter 05 says 10,000 (spec gap).");
        Assert.AreEqual(10_000L, limits.MaxGeometryPaths);
        Assert.AreEqual(1_000_000L, limits.MaxGeometryPathCommands);
        Assert.AreEqual(4_096L, limits.MaxGeometryConnectionSites);
        Assert.AreEqual(256L, limits.MaxGeometryHandles);
    }

    [TestMethod]
    public void TheSevenLimits_HaveIdentifiers_AreReadByIdentifier_AndFailByDefault()
    {
        var limits = new ResourceLimits { MaxGeometryPaths = 7, MaxGeometryConnectionSites = 8, MaxGeometryHandles = 9 };

        Assert.AreEqual(7L, limits.Get(LimitIds.MaxGeometryPaths));
        Assert.AreEqual(8L, limits.Get(LimitIds.MaxGeometryConnectionSites));
        Assert.AreEqual(9L, limits.Get(LimitIds.MaxGeometryHandles));
        Assert.AreEqual("MaxGeometryPaths", LimitIds.MaxGeometryPaths.Name);
        Assert.AreEqual("MaxGeometryConnectionSites", LimitIds.MaxGeometryConnectionSites.Name);
        Assert.AreEqual("MaxGeometryHandles", LimitIds.MaxGeometryHandles.Name);
        foreach (LimitId id in s_sevenLimits)
        {
            Assert.AreEqual(LimitAction.Fail, limits.GetAction(id), id.Name);
        }
    }

    [TestMethod]
    public void ThePresets_GiveEachOfTheSevenLimits_TheValueOfTheCatalog()
    {
        // The rows of section 8.1 of chapter 05: untrusted, server, trusted desktop.
        (LimitId Id, long Untrusted, long Server, long Desktop)[] rows =
        [
            (LimitIds.MaxShapesPerSlide, 10_000, 100_000, 1_000_000),
            (LimitIds.MaxGroupDepth, 32, 64, 256),
            (LimitIds.MaxGeometryGuides, 1_000, 10_000, 100_000),
            (LimitIds.MaxGeometryPaths, 1_000, 10_000, 100_000),
            (LimitIds.MaxGeometryPathCommands, 100_000, 1_000_000, 10_000_000),
            (LimitIds.MaxGeometryConnectionSites, 1_024, 4_096, 65_536),
            (LimitIds.MaxGeometryHandles, 256, 256, 4_096),
        ];

        foreach ((LimitId id, long untrusted, long server, long desktop) in rows)
        {
            Assert.AreEqual(untrusted, ResourceLimits.Untrusted.Get(id), id.Name + " (Untrusted)");
            Assert.AreEqual(server, ResourceLimits.Server.Get(id), id.Name + " (Server)");
            Assert.AreEqual(desktop, ResourceLimits.TrustedDesktop.Get(id), id.Name + " (TrustedDesktop)");
        }

        Assert.HasCount(7, rows);
        CollectionAssert.AreEqual(s_sevenLimits, rows.Select(static row => row.Id).ToArray());
    }

    [TestMethod]
    public void AGeometryLimitOfZeroOrLess_IsRejectedByValidate()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ResourceLimits { MaxGeometryPaths = 0 }.Validate());
        Assert.ThrowsExactly<ArgumentException>(() => new ResourceLimits { MaxGeometryConnectionSites = -1 }.Validate());
        Assert.ThrowsExactly<ArgumentException>(() => new ResourceLimits { MaxGeometryHandles = 0 }.Validate());
    }

    // ---- shapes per tree (FR-SHP-301) ----

    [TestMethod]
    [Requirement("FR-SHP-301")]
    public void ShapesAtTheLimit_Load()
    {
        Tree run = ReadTree(Sp(21) + Sp(22) + Sp(23), new ResourceLimits { MaxShapesPerSlide = 3 });

        Assert.AreEqual(3, run.Result.ShapeCount);
        Assert.HasCount(3, run.Shapes.Shapes);
        Assert.IsEmpty(run.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-SHP-301")]
    public void OneShapeOverTheLimit_FailsTheLoad_WithTheLimitAndThePart()
    {
        var limits = new ResourceLimits { MaxShapesPerSlide = 3 };
        var sink = new CollectingDiagnosticsSink();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => _ = ReadTree(Sp(21) + Sp(22) + Sp(23) + Sp(24), limits, sink: sink));

        Assert.AreEqual(LimitIds.MaxShapesPerSlide, exception.LimitId);
        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Diagnostic diagnostic = sink.Diagnostics.Single(d => d.Code.Value == "PS0511");
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
        Assert.AreEqual("MaxShapesPerSlide", diagnostic.Arguments.Single(a => a.Key == "limit").Value);
    }

    [TestMethod]
    [Requirement("FR-SHP-301")]
    public void TheShapesOfGroups_AndUnknownShapes_CountAgainstTheLimitOfTheWholeTree()
    {
        string content = Group(10, Sp(11) + Sp(12)) + "<f:future xmlns:f=\"urn:future\"/>";
        var limits = new ResourceLimits { MaxShapesPerSlide = 4 };

        Assert.AreEqual(4, ReadTree(content, limits).Result.ShapeCount, "A group, its two shapes and an unknown element are four shapes.");
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => _ = ReadTree(content + Sp(13), limits));
    }

    // ---- group depth (FR-SHP-302) ----

    [TestMethod]
    [Requirement("FR-SHP-302")]
    public void GroupsAtTheDepthLimit_AreModeled_AndNothingIsReported()
    {
        Tree run = ReadTree(Group(10, Group(11, Sp(12))), new ResourceLimits { MaxGroupDepth = 2 });

        Assert.AreEqual(3, run.Result.ShapeCount);
        var outer = (GroupShape)run.Shapes.Shapes.Single();
        var inner = (GroupShape)outer.Shapes.Single();
        Assert.IsInstanceOfType<AutoShape>(inner.Shapes.Single());
        Assert.IsFalse(inner.Preserved.Any(static p => p.LocalName == "grpSp"));
        Assert.IsEmpty(run.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-SHP-302")]
    public void AGroupOneLevelBeyondTheLimit_IsKeptAsAPayloadOfTheDeepestModeledGroup_AndPS0911IsReported()
    {
        string tooDeep = Group(12, Sp(13) + Group(14, Sp(15)));
        Tree run = ReadTree(Group(10, Sp(11) + Group(16, Sp(17) + tooDeep + Sp(18))), new ResourceLimits { MaxGroupDepth = 2 });

        var outer = (GroupShape)run.Shapes.Shapes.Single();
        var deepest = (GroupShape)outer.Shapes[1];

        // The deepest modeled group holds its two shapes; the element beyond the limit is no shape of the model.
        Assert.HasCount(2, deepest.Shapes);
        Assert.IsInstanceOfType<AutoShape>(deepest.Shapes[0]);
        Assert.IsInstanceOfType<AutoShape>(deepest.Shapes[1]);
        Assert.AreEqual(5, run.Result.ShapeCount, "The outer group, its shape, the deepest group and its two shapes; nothing of the opaque element.");
        PreservedPayload payload = deepest.Preserved.Single(static p => p.LocalName == "grpSp");
        Assert.AreEqual(PreservedKind.Element, payload.Kind);
        Assert.AreEqual("grpSp", payload.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), payload.Anchor, "It keeps its place between the two shapes.");
        Assert.AreEqual(Normalize(Element(tooDeep)), Normalize(Element(payload.Text!)), "Verbatim, nested content included.");

        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual("PS0911", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-SHP-302")]
    public void SeveralGroupsBeyondTheLimit_ReportPS0911OncePerTree_AndKeepEachOfThem()
    {
        string TooDeep(int id)
        {
            return Group(id, Sp(id + 1));
        }

        string content = Group(10, Group(11, TooDeep(12) + TooDeep(13))) + Group(20, Group(21, TooDeep(22)));
        Tree run = ReadTree(content, new ResourceLimits { MaxGroupDepth = 2 });

        Assert.AreEqual(1, run.Sink.Diagnostics.Count(d => d.Code.Value == "PS0911"));
        var first = (GroupShape)((GroupShape)run.Shapes.Shapes[0]).Shapes.Single();
        var second = (GroupShape)((GroupShape)run.Shapes.Shapes[1]).Shapes.Single();
        Assert.AreEqual(2, first.Preserved.Count(static p => p.LocalName == "grpSp"));
        Assert.AreEqual(1, second.Preserved.Count(static p => p.LocalName == "grpSp"));
        Assert.AreEqual(4, run.Result.ShapeCount, "Four modeled groups; the groups and the shape beyond the limit are not counted.");
    }

    [TestMethod]
    [Requirement("FR-SHP-302")]
    public void PS0911_IsReportedAgain_ForTheNextTree()
    {
        var sink = new CollectingDiagnosticsSink();
        var limits = new ResourceLimits { MaxGroupDepth = 1 };

        _ = ReadTree(Group(10, Group(11, Sp(12))), limits, sink: sink, partName: "/ppt/slides/slide1.xml");
        _ = ReadTree(Group(10, Group(11, Sp(12))), limits, sink: sink, partName: "/ppt/slides/slide2.xml");

        CollectionAssert.AreEqual(
            s_twoSlides,
            sink.Diagnostics.Where(d => d.Code.Value == "PS0911").Select(static d => d.Location?.PartName).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SHP-302")]
    public void TheContentBeyondTheDepthLimit_IsWrittenBackUnchanged()
    {
        string tooDeep = Group(14, Sp(15));
        string content = Group(10, Group(11, Sp(12) + tooDeep + Sp(13)));
        Tree run = ReadTree(content, new ResourceLimits { MaxGroupDepth = 2 }, withPreserver: true);

        XElement written = Write(run);

        Assert.AreEqual(
            Normalize(XElement.Parse("<p:spTree" + Namespaces + ">" + RootHeader + content + "</p:spTree>")),
            Normalize(written),
            "The tree is written as it was read, the group beyond the limit included, at its place.");
    }

    // ---- cancellation of tree reading (FR-SHP-300) ----

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void ReadingATree_WithACancelledToken_ThrowsBeforeReadingAShape()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        int calls = 0;
        var seams = new ShapeTreeSeams { PictureFactory = (_, _) => { calls++; return null; } };

        Assert.Throws<OperationCanceledException>(() => _ = ReadTree("<p:pic/>", token: cancellation.Token, seams: seams));
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void ReadingATree_ThatIsCancelledWhileItIsRead_StopsWithinAFewShapes()
    {
        using var cancellation = new CancellationTokenSource();
        int calls = 0;
        var seams = new ShapeTreeSeams
        {
            PictureFactory = (_, _) =>
            {
                calls++;
                if (calls == 5)
                {
                    cancellation.Cancel();
                }

                return null;
            },
        };
        string content = string.Concat(Enumerable.Repeat("<p:pic/>", 500));

        Assert.Throws<OperationCanceledException>(() => _ = ReadTree(content, token: cancellation.Token, seams: seams));

        Assert.IsGreaterThanOrEqualTo(5, calls);
        Assert.IsLessThan(500, calls, "The reader looks at the token every 64 shapes, so it stops long before the end.");
        Assert.IsLessThanOrEqualTo(64, calls);
    }

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void ReadingATree_WithATokenThatIsNotCancelled_ReadsEveryShape()
    {
        using var cancellation = new CancellationTokenSource();
        string content = string.Concat(Enumerable.Repeat("<p:pic/>", 300));

        Tree run = ReadTree(content, token: cancellation.Token);

        Assert.AreEqual(300, run.Result.ShapeCount);
    }

    // ---- geometry limits when reading (FR-SHP-303) ----

    public static IEnumerable<object[]> GeometryLimitCases =>
    [
        ["MaxGeometryGuides", "guides"],
        ["MaxGeometryPathCommands", "commands"],
        ["MaxGeometryPaths", "paths"],
        ["MaxGeometryConnectionSites", "sites"],
        ["MaxGeometryHandles", "handles"],
    ];

    [TestMethod]
    [Requirement("FR-SHP-303")]
    [DynamicData(nameof(GeometryLimitCases))]
    public void Geometry_AtALimit_IsReadWhole(string limit, string kind)
    {
        GeometryRead run = ReadGeometry(CustomGeometryXml(kind, 3), LimitsOf(limit, 3));

        Assert.IsFalse(run.Read.LimitExceeded);
        Assert.IsEmpty(run.Sink.Diagnostics);
        Assert.AreEqual(3, CountOf(run.Read.Geometry, kind));
    }

    [TestMethod]
    [Requirement("FR-SHP-303")]
    [DynamicData(nameof(GeometryLimitCases))]
    public void Geometry_OneOverALimit_KeepsTheLimitedPart_PreservesTheRest_AndReportsPS0907Once(string limit, string kind)
    {
        GeometryRead run = ReadGeometry(CustomGeometryXml(kind, 4), LimitsOf(limit, 3), withRecorder: true);

        Assert.IsTrue(run.Read.LimitExceeded);
        Assert.AreEqual(3, CountOf(run.Read.Geometry, kind), "The model holds the limit; the rest stays in the file.");
        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual("PS0907", diagnostic.Code.Value);
        Assert.AreEqual(limit, diagnostic.Arguments.Single(a => a.Key == "reference").Value);
        Assert.AreEqual("(whole geometry)", diagnostic.Arguments.Single(a => a.Key == "guide").Value);
        Assert.AreEqual(1, run.Read.Preserved.Sum(static p => p.Payloads.Length), "The element over the limit is kept verbatim, once.");
    }

    [TestMethod]
    [Requirement("FR-SHP-303")]
    public void Geometry_FarOverALimit_ReportsPS0907Once()
    {
        GeometryRead run = ReadGeometry(CustomGeometryXml("sites", 10), LimitsOf("MaxGeometryConnectionSites", 3));

        Assert.AreEqual(1, run.Sink.Diagnostics.Count);
        Assert.HasCount(3, run.Read.Geometry.ConnectionSites);
    }

    // ---- geometry limits when evaluating (FR-SHP-303) ----

    [TestMethod]
    [Requirement("FR-SHP-303")]
    [DynamicData(nameof(GeometryLimitCases))]
    public void EvaluatedGeometry_AtALimit_IsWhole(string limit, string kind)
    {
        CustomGeometry geometry = ReadGeometry(CustomGeometryXml(kind, 3), ResourceLimits.Server).Read.Geometry;
        var sink = new CollectingDiagnosticsSink();

        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, s_size, s_size, new DiagnosticsReporter(sink), LimitsOf(limit, 3));

        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(kind is "paths" ? 3 : 1, evaluated.Paths.Count);
        Assert.AreEqual(kind is "sites" ? 3 : 0, evaluated.ConnectionSites.Count);
        Assert.AreEqual(kind is "handles" ? 3 : 0, evaluated.Handles.Count);
    }

    [TestMethod]
    [Requirement("FR-SHP-303")]
    [DynamicData(nameof(GeometryLimitCases))]
    public void EvaluatedGeometry_OneOverALimit_IsEmpty_AndReportsPS0907(string limit, string kind)
    {
        CustomGeometry geometry = ReadGeometry(CustomGeometryXml(kind, 4), ResourceLimits.Server).Read.Geometry;
        var sink = new CollectingDiagnosticsSink();

        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, s_size, s_size, new DiagnosticsReporter(sink), LimitsOf(limit, 3));

        Assert.IsEmpty(evaluated.Paths);
        Assert.IsEmpty(evaluated.ConnectionSites);
        Assert.IsEmpty(evaluated.Handles);
        Assert.AreEqual(new EvaluatedRect(0, 0, 1000, 1000), evaluated.TextRect, "The whole shape is the text rectangle of empty geometry.");
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0907", diagnostic.Code.Value);
        Assert.AreEqual(limit, diagnostic.Arguments.Single(a => a.Key == "reference").Value);
        Assert.AreEqual("(whole geometry)", diagnostic.Arguments.Single(a => a.Key == "guide").Value);
    }

    [TestMethod]
    [Requirement("FR-SHP-303")]
    public void EvaluatedGeometry_UsesTheDefaultLimits_WhenNoneAreGiven()
    {
        long limit = ResourceLimits.Server.MaxGeometryHandles;
        CustomGeometry at = ReadGeometry(CustomGeometryXml("handles", (int)limit), ResourceLimits.Server).Read.Geometry;
        CustomGeometry over = ReadGeometry(CustomGeometryXml("handles", (int)limit + 1), ResourceLimits.Server with { MaxGeometryHandles = limit + 1 }).Read.Geometry;
        var sink = new CollectingDiagnosticsSink();

        EvaluatedGeometry whole = GeometryEvaluator.Evaluate(at, s_size, s_size, new DiagnosticsReporter(sink));
        EvaluatedGeometry empty = GeometryEvaluator.Evaluate(over, s_size, s_size, new DiagnosticsReporter(sink));

        Assert.HasCount((int)limit, whole.Handles);
        Assert.IsEmpty(empty.Handles);
        Assert.AreEqual("PS0907", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [Requirement("FR-SHP-303")]
    public void EvaluatedGeometry_OverALimit_StaysEmptyForTheNextEvaluation_AndTheGeometryIsUnchanged()
    {
        CustomGeometry geometry = ReadGeometry(CustomGeometryXml("paths", 4), ResourceLimits.Server).Read.Geometry;

        EvaluatedGeometry empty = GeometryEvaluator.Evaluate(geometry, s_size, s_size, null, LimitsOf("MaxGeometryPaths", 3));
        EvaluatedGeometry whole = GeometryEvaluator.Evaluate(geometry, s_size, s_size, null, LimitsOf("MaxGeometryPaths", 4));

        Assert.IsEmpty(empty.Paths);
        Assert.HasCount(4, whole.Paths);
        Assert.HasCount(4, geometry.Paths);
    }

    // ---- cancellation of evaluation (FR-SHP-300) ----

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void Evaluation_WithACancelledToken_Throws_ForPresetAndCustomGeometry()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CustomGeometry custom = ReadGeometry(CustomGeometryXml("paths", 1), ResourceLimits.Server).Read.Geometry;

        Assert.Throws<OperationCanceledException>(() => GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.Rectangle), s_size, s_size, null, null, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => GeometryEvaluator.Evaluate(custom, s_size, s_size, null, null, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => GeometryEvaluator.EvaluateWarp(PresetTextWarp.Wave1, [], s_size, s_size, null, null, cancellation.Token));
    }

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void Evaluation_ThatIsCancelledBeforeTheGuides_StopsInTheGuideLoop()
    {
        // The first guide refers to a name that does not exist, which is reported to the sink before the guides are computed; the sink cancels.
        var builder = new StringBuilder("<a:custGeom><a:gdLst><a:gd name=\"first\" fmla=\"val nowhere\"/>");
        for (int i = 0; i < 3000; i++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<a:gd name=\"g{i}\" fmla=\"val {i}\"/>");
        }

        builder.Append("</a:gdLst><a:pathLst/></a:custGeom>");
        CustomGeometry geometry = ReadGeometry(builder.ToString(), ResourceLimits.Server).Read.Geometry;
        using var cancellation = new CancellationTokenSource();
        var reporter = new DiagnosticsReporter(new CancellingSink(cancellation));

        Assert.Throws<OperationCanceledException>(() => GeometryEvaluator.Evaluate(geometry, s_size, s_size, reporter, null, cancellation.Token));
        Assert.IsTrue(cancellation.IsCancellationRequested);
    }

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void Evaluation_ThatIsCancelledBeforeThePaths_StopsInThePathLoop()
    {
        var builder = new StringBuilder("<a:custGeom><a:pathLst><a:path><a:moveTo><a:pt x=\"nowhere\" y=\"0\"/></a:moveTo>");
        for (int i = 0; i < 5000; i++)
        {
            builder.Append("<a:lnTo><a:pt x=\"1\" y=\"1\"/></a:lnTo>");
        }

        builder.Append("</a:path></a:pathLst></a:custGeom>");
        CustomGeometry geometry = ReadGeometry(builder.ToString(), ResourceLimits.Server).Read.Geometry;
        using var cancellation = new CancellationTokenSource();
        var reporter = new DiagnosticsReporter(new CancellingSink(cancellation));

        Assert.Throws<OperationCanceledException>(() => GeometryEvaluator.Evaluate(geometry, s_size, s_size, reporter, null, cancellation.Token));
    }

    [TestMethod]
    [Requirement("FR-SHP-300")]
    public void Evaluation_WithATokenThatIsNotCancelled_ReturnsTheSameGeometryAsWithoutOne()
    {
        CustomGeometry geometry = ReadGeometry(CustomGeometryXml("paths", 3), ResourceLimits.Server).Read.Geometry;
        using var cancellation = new CancellationTokenSource();

        EvaluatedGeometry plain = GeometryEvaluator.Evaluate(geometry, s_size, s_size);
        EvaluatedGeometry watched = GeometryEvaluator.Evaluate(geometry, s_size, s_size, null, null, cancellation.Token);

        Assert.HasCount(3, watched.Paths);
        Assert.AreEqual(plain.PathBounds, watched.PathBounds);
        Assert.AreEqual(plain.Paths.Count, watched.Paths.Count);
    }

    // ---- shape tree harness ----

    private sealed class Tree
    {
        public required ShapeTree Shapes { get; init; }

        public required ShapeTreeReadResult Result { get; init; }

        public required CollectingDiagnosticsSink Sink { get; init; }

        public required OperationScope Scope { get; init; }

        public required PagePartLayout? Layout { get; init; }
    }

    private static Tree ReadTree(
        string treeContent,
        ResourceLimits? limits = null,
        ShapeTreeSeams? seams = null,
        CollectingDiagnosticsSink? sink = null,
        bool withPreserver = false,
        string partName = PartName,
        CancellationToken token = default)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + RootHeader + treeContent + "</p:spTree></p:cSld></p:sld>";
        sink ??= new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: token);
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), partName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        AlternateContentPreserver? preserver = withPreserver ? new AlternateContentPreserver(recorder, reader) : null;
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        PagePartLayout? layout = null;
        if (preserver is not null)
        {
            AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
            layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill);
        }
        else
        {
            recorder.Complete();
        }

        return new Tree { Shapes = tree, Result = result, Sink = sink, Scope = scope, Layout = layout };
    }

    private const string RootHeader =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private static string Sp(int id)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"S" + id.ToString(CultureInfo.InvariantCulture)
            + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Group(int id, string inner)
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"G" + id.ToString(CultureInfo.InvariantCulture)
            + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + inner + "</p:grpSp>";
    }

    // The tree written back with the default page writer.
    private static XElement Write(Tree run)
    {
        OperationScope scope = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter(null, ShapeReadState.Empty);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope, run.Layout!.MceContext, PartName);
            AlternateContentSave save = run.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, PartName);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, run.Layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, run.Shapes);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, run.Shapes);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(run.Shapes);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        stream.Position = 0;
        using var text = new StreamReader(stream, Encoding.UTF8);
        return XElement.Parse(text.ReadToEnd()).Descendants(XName.Get("spTree", P)).Single();
    }

    private static XElement Element(string xml)
    {
        return XElement.Parse("<root" + Namespaces + ">" + xml + "</root>").Elements().Single();
    }

    // Markup with the namespace declarations left out and the attributes in name order: neither carries meaning in XML.
    private static string Normalize(XElement element)
    {
        var copy = new XElement(element.Name, element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .OrderBy(static attribute => attribute.Name.NamespaceName, StringComparer.Ordinal)
            .ThenBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
            .Select(static attribute => new XAttribute(attribute.Name, attribute.Value)));
        foreach (XNode node in element.Nodes())
        {
            copy.Add(node is XElement child ? XElement.Parse(Normalize(child)) : node);
        }

        return copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    // ---- geometry harness ----

    private sealed class GeometryRead
    {
        public required CustomGeometryRead Read { get; init; }

        public required CollectingDiagnosticsSink Sink { get; init; }
    }

    private static GeometryRead ReadGeometry(string custGeom, ResourceLimits limits, bool withRecorder = false)
    {
        string xml = "<p:spPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\">" + custGeom + "</p:spPr>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var node = new GroupShape();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        while (!CustomGeometryReader.IsCustomGeometry(reader))
        {
            Assert.IsTrue(reader.Read(), "The XML has no a:custGeom.");
        }

        CustomGeometryRead read = CustomGeometryReader.Read(context, reader, withRecorder ? recorder : null);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return new GeometryRead { Read = read, Sink = sink };
    }

    // The limits of the load with one geometry limit set to a value and the others at their Server defaults.
    private static ResourceLimits LimitsOf(string limit, long value)
    {
        return limit switch
        {
            "MaxGeometryGuides" => ResourceLimits.Server with { MaxGeometryGuides = value },
            "MaxGeometryPathCommands" => ResourceLimits.Server with { MaxGeometryPathCommands = value },
            "MaxGeometryPaths" => ResourceLimits.Server with { MaxGeometryPaths = value },
            "MaxGeometryConnectionSites" => ResourceLimits.Server with { MaxGeometryConnectionSites = value },
            "MaxGeometryHandles" => ResourceLimits.Server with { MaxGeometryHandles = value },
            _ => throw new ArgumentException("Not a geometry limit: " + limit, nameof(limit)),
        };
    }

    // A geometry with `count` of the kind and, except for paths, one path with one command.
    private static string CustomGeometryXml(string kind, int count)
    {
        var builder = new StringBuilder("<a:custGeom>");
        if (kind == "guides")
        {
            builder.Append("<a:gdLst>");
            for (int i = 0; i < count; i++)
            {
                builder.Append(CultureInfo.InvariantCulture, $"<a:gd name=\"g{i}\" fmla=\"val {i}\"/>");
            }

            builder.Append("</a:gdLst>");
        }

        if (kind == "handles")
        {
            builder.Append("<a:ahLst>");
            for (int i = 0; i < count; i++)
            {
                builder.Append("<a:ahXY><a:pos x=\"").Append(i.ToString(CultureInfo.InvariantCulture)).Append("\" y=\"0\"/></a:ahXY>");
            }

            builder.Append("</a:ahLst>");
        }

        if (kind == "sites")
        {
            builder.Append("<a:cxnLst>");
            for (int i = 0; i < count; i++)
            {
                builder.Append("<a:cxn ang=\"0\"><a:pos x=\"").Append(i.ToString(CultureInfo.InvariantCulture)).Append("\" y=\"0\"/></a:cxn>");
            }

            builder.Append("</a:cxnLst>");
        }

        builder.Append("<a:pathLst>");
        switch (kind)
        {
            case "paths":
                for (int i = 0; i < count; i++)
                {
                    builder.Append("<a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"5\" y=\"5\"/></a:lnTo></a:path>");
                }

                break;
            case "commands":
                builder.Append("<a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>");
                for (int i = 1; i < count; i++)
                {
                    builder.Append("<a:lnTo><a:pt x=\"5\" y=\"5\"/></a:lnTo>");
                }

                builder.Append("</a:path>");
                break;
            default:
                builder.Append("<a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"5\" y=\"5\"/></a:lnTo></a:path>");
                break;
        }

        builder.Append("</a:pathLst></a:custGeom>");
        return builder.ToString();
    }

    private static int CountOf(CustomGeometry geometry, string kind)
    {
        return kind switch
        {
            "guides" => geometry.Guides.Count,
            "commands" => geometry.Paths.Sum(static p => p.Commands.Count),
            "paths" => geometry.Paths.Count,
            "sites" => geometry.ConnectionSites.Count,
            "handles" => geometry.Handles.Count,
            _ => throw new ArgumentException("Not a kind: " + kind, nameof(kind)),
        };
    }

    // Cancels an operation when the first diagnostic arrives, as a caller that stops an evaluation after the first problem would.
    private sealed class CancellingSink : IDiagnosticsSink
    {
        private readonly CancellationTokenSource _source;

        public CancellingSink(CancellationTokenSource source)
        {
            _source = source;
        }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            _source.Cancel();
            return DiagnosticAction.Continue;
        }
    }
}
