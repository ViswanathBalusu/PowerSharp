// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// Graphs of effects (T24.24.03): the first page has chains and trees that are lists, each beside the list; the second one has graphs that no list can say, of which the first supported
/// effects are drawn.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-SCN-183")]
[Requirement("TR-SCN-009")]
public sealed class EffectDagVisualTests
{
    // PowerPoint's pictures decide about the first page only; the others are reported and not alike.
    internal static readonly VisualFixture Fixture = new("effect-dag", "Scene", CreateDeck, 0.95) { Scope = ScoreScope.Shape, Margin = 24, Ignored = "other " };

    private const string Shape = "<a:effect ref=\"fillLine\"/>";
    private const string Shadow = "<a:outerShdw blurRad=\"63500\" dist=\"101600\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\"><a:srgbClr val=\"203050\"><a:alpha val=\"60000\"/></a:srgbClr></a:outerShdw>";
    private const string Glow = "<a:glow rad=\"127000\"><a:srgbClr val=\"E0A020\"><a:alpha val=\"70000\"/></a:srgbClr></a:glow>";
    private const string Reflection = "<a:reflection blurRad=\"6350\" stA=\"60000\" endA=\"0\" endPos=\"60000\" dir=\"5400000\" sy=\"-100000\" algn=\"bl\" rotWithShape=\"0\"/>";
    private const string Blur = "<a:blur rad=\"50800\" grow=\"1\"/>";
    private const string SoftEdge = "<a:softEdge rad=\"101600\"/>";

    // The same effects as the constants above.
    private static readonly EffectList s_shadow = new(OuterShadow: new OuterShadow(
        Rgb(0x20, 0x30, 0x50).WithAlpha(Ratio.FromPercent(60)), Length.FromPoints(5), Length.FromPoints(8), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, false));

    private static readonly EffectList s_glow = new(Glow: new Glow(Rgb(0xE0, 0xA0, 0x20).WithAlpha(Ratio.FromPercent(70)), Length.FromPoints(10)));

    private static readonly EffectList s_reflection = new(Reflection: PowerSharp.Formatting.Reflection.Default with
    {
        BlurRadius = Length.FromPoints(0.5),
        StartOpacity = Ratio.FromPercent(60),
        EndOpacity = Ratio.Zero,
        EndPosition = Ratio.FromPercent(60),
        Direction = Angle.FromDegrees(90),
        ScaleY = Ratio.FromPercent(-100),
        Alignment = RectAlignment.BottomLeft,
        RotateWithShape = false,
    });

    private static readonly EffectList s_blur = new(Blur: new Blur(Length.FromPoints(4)));
    private static readonly EffectList s_softEdge = new(SoftEdge: new SoftEdge(Length.FromPoints(8)));

    private static readonly (string Name, string Graph, EffectList List)[] s_linear =
    [
        ("shadow", Graph("sib", Shadow + Shape), s_shadow),
        ("glow", Graph("sib", Tree(Shape + Glow) + Shape), s_glow),
        ("reflection", Graph("tree", "<a:cont type=\"sib\">" + Reflection + Shape + "</a:cont>"), s_reflection),
        ("siblings", Graph("sib", Glow + Shadow + Shape), s_shadow with { Glow = s_glow.Glow }),
        ("chain", Graph("tree", SoftEdge + Shadow), s_shadow with { SoftEdge = s_softEdge.SoftEdge }),
        ("blur", Graph("tree", Tree(Blur)), s_blur),
    ];

    private static readonly (string Name, string Graph)[] s_others =
    [
        ("blend", Graph("tree", Glow + $"<a:blend blend=\"mult\"><a:cont type=\"sib\">{Shadow}</a:cont></a:blend>")),
        ("two glows", Graph("sib", Glow + "<a:glow rad=\"50800\"><a:srgbClr val=\"C02040\"/></a:glow>" + Shape)),
        ("outset", Graph("tree", "<a:alphaOutset rad=\"50800\"/>" + Shadow)),
        ("two branches", Graph("sib", Tree(Blur + Glow) + Shadow + Shape)),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Shapes_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    /// <summary>The graph and the list beside it have the same pixels.</summary>
    [TestMethod]
    public void ALinearGraph_LooksLikeItsList()
    {
        using Presentation deck = Fixture.Load();
        RgbaImage page = Fixture.Render(deck, 1);
        foreach ((string name, _, _) in s_linear)
        {
            RgbaImage graph = Picture("graph " + name);

            Assert.AreEqual(0, ImageComparer.Compare(Picture("list " + name), graph).Pixels.MaxChannelDifference, name);

            // There is more than the shape and the paper.
            Assert.IsGreaterThan(20, graph.Pixels.Chunk(4).Select(static pixel => (pixel[0], pixel[1], pixel[2])).Distinct().Count(), name);
        }

        RgbaImage Picture(string name)
        {
            (int x, int y, int width, int height) = Fixture.Area(deck, VisualFixture.Shapes(deck, 1).Single(shape => shape.Name == name), page);
            return page.Crop(x, y, width, height);
        }
    }

    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 4)]
    public void OnlyTheOtherGraphs_AreReported(int page, int expected)
    {
        using Presentation deck = Fixture.Load();
        var sink = new RecordingDiagnosticsSink();
        using var session = RenderSession.Create(deck, new RenderOptions { Fonts = TestFonts.Options, Diagnostics = sink });

        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[page - 1]);

        Assert.AreEqual(expected, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2404"));
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Slide linear = AddSlide(deck);
        for (int i = 0; i < s_linear.Length; i++)
        {
            double x = 60 + (i % 3 * 300);
            double y = 60 + (i / 3 * 240);
            AddLabel(linear, x, y - 36, 240, s_linear[i].Name + ": graph and list");
            Add(linear, "graph " + s_linear[i].Name, x, y, Read(s_linear[i].Graph));
            Add(linear, "list " + s_linear[i].Name, x + 144, y, s_linear[i].List);
        }

        Slide others = AddSlide(deck);
        for (int i = 0; i < s_others.Length; i++)
        {
            double x = 60 + (i * 220);
            AddLabel(others, x, 100, 200, s_others[i].Name);
            Add(others, "other " + s_others[i].Name, x, 140, Read(s_others[i].Graph));
        }

        return deck;
    }

    private static void Add(Slide slide, string name, double x, double y, EffectProperties effects)
    {
        AutoShape shape = AddShape(slide, name, PresetShape.RoundRectangle, x, y, 88, 100, Blue);
        shape.Format.Line = Line(3);
        shape.Format.Effects = effects;
    }

    // The writer gives the text of the graph back, and the reader of VisualFixture.Load makes its tree.
    private static EffectDag Read(string graph)
    {
        return new EffectDag(new EffectContainer(), new EffectDagSource(graph, []), isComplete: true);
    }

    private static string Graph(string type, string children)
    {
        return $"<a:effectDag xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" type=\"{type}\">{children}</a:effectDag>";
    }

    private static string Tree(string children)
    {
        return $"<a:cont type=\"tree\">{children}</a:cont>";
    }
}
