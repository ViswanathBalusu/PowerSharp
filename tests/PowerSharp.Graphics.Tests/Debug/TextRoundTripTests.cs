// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Debug;

// The sweep-gradient paint and the layer's compositing operator in the debug text format (T03.14.04, FR-DLS-087): the text of the writer
// written out by hand, the reader's side of each construct (every operator by its name, any clause order, restated defaults, hex colors,
// errors with their line and column), read(write(list)) for a list with each of them, and the structural comparer and the content hash
// seeing every field. The expected text is written here from docs/formats/psdl-text.md, not taken from the writer.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-087")]
public sealed class TextRoundTripTests
{
    // A complete header: the lines of the commands start at line 5.
    private const string Header = "psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\n";

    private const string SquarePath = "M 0 0 L 10 0 L 10 10 L 0 10 Z";

    // The 13 operators in the order of the grammar (section 5.8), each with the value that the enumeration gives it.
    private static readonly (string Name, CompositeOperator Value)[] s_operators =
    [
        ("SourceOver", CompositeOperator.SourceOver),
        ("Clear", CompositeOperator.Clear),
        ("Copy", CompositeOperator.Copy),
        ("Destination", CompositeOperator.Destination),
        ("DestinationOver", CompositeOperator.DestinationOver),
        ("SourceIn", CompositeOperator.SourceIn),
        ("DestinationIn", CompositeOperator.DestinationIn),
        ("SourceOut", CompositeOperator.SourceOut),
        ("DestinationOut", CompositeOperator.DestinationOut),
        ("SourceAtop", CompositeOperator.SourceAtop),
        ("DestinationAtop", CompositeOperator.DestinationAtop),
        ("Xor", CompositeOperator.Xor),
        ("PlusLighter", CompositeOperator.PlusLighter),
    ];

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    // ------------------------------------------------------------------ the writer

    [TestMethod]
    public void SweepGradient_IsWrittenAsInTheGrammar_WithDefaultsOmitted()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Square());
        PaintId full = builder.AddPaint(new SweepGradientPaint(
            new PointF(50f, 50f),
            0f,
            6.2832f,
            Stops(),
            ExtendMode.Reflect,
            GradientSpace.LinearSrgb,
            AlphaInterpolation.Straight,
            Matrix3x2.CreateTranslation(5f, 6f)));
        PaintId plain = builder.AddPaint(new SweepGradientPaint(new PointF(0.5f, 2f), 1.5707964f, -0.5f, Stops()));
        builder.FillPath(path, full);
        builder.FillPath(path, plain, FillRule.EvenOdd);

        string text = DisplayListTextWriter.ToText(builder.Build());

        Assert.AreEqual(
            Header
            + "path1 = " + SquarePath + "\n"
            + "paint1 = SweepGradient center (50 50) startAngle 0 endAngle 6.2832 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) extend Reflect space LinearSrgb alpha Straight transform [1 0 0 1 5 6]\n"
            + "FillPath path1 paint1 NonZero\n"
            + "paint2 = SweepGradient center (0.5 2) startAngle 1.5708 endAngle -0.5 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)\n"
            + "FillPath path1 paint2 EvenOdd\n",
            text);
    }

    [TestMethod]
    public void CompositeOperator_IsWrittenOnlyWhenItIsNotSourceOver_BetweenBlendAndIsolated()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.PushLayer(new LayerParams(0.5f, BlendMode.Multiply, true, composite: CompositeOperator.Xor));
        builder.PopLayer();
        builder.PushLayer(new LayerParams(0.25f, BlendMode.Screen, true, composite: CompositeOperator.SourceOver));
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, composite: CompositeOperator.PlusLighter, bounds: new RectangleF(1f, 2f, 3f, 4f)));
        builder.PopLayer();

        string text = DisplayListTextWriter.ToText(builder.Build());

        Assert.AreEqual(
            Header
            + "PushLayer opacity 0.5 blend Multiply composite Xor isolated\n"
            + "PopLayer\n"
            + "PushLayer opacity 0.25 blend Screen isolated\n"
            + "PopLayer\n"
            + "PushLayer opacity 1 composite PlusLighter bounds (1 2 3 4)\n"
            + "PopLayer\n",
            text);
    }

    [TestMethod]
    public void ListWithoutTheNewConstructs_HasNoTraceOfThemInItsText()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Square());
        PaintId linear = builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops()));
        using (builder.Layer(new LayerParams(0.5f, BlendMode.Multiply, true)))
        {
            builder.FillPath(path, linear);
        }

        string text = DisplayListTextWriter.ToText(builder.Build());

        Assert.AreEqual(
            Header
            + "PushLayer opacity 0.5 blend Multiply isolated\n"
            + "  path1 = " + SquarePath + "\n"
            + "  paint1 = LinearGradient start (0 0) end (10 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)\n"
            + "  FillPath path1 paint1 NonZero\n"
            + "PopLayer\n",
            text);
        Assert.IsFalse(text.Contains("Sweep", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("composite", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ round trips

    [TestMethod]
    public void SweepGradient_ReadFromItsText_IsTheSamePaintAndWritesTheSameText()
    {
        string text = Header
            + "path1 = " + SquarePath + "\n"
            + "paint1 = SweepGradient center (50 50) startAngle 0.25 endAngle 6.2832 stop 0 rgba(1 0 0 1) stop 0.5 rgba(0 0 1 0.5) stop 1 rgba(1 0 0 1) extend Repeat space LinearSrgb alpha Straight transform [1 0.25 -0.25 1 3 4]\n"
            + "FillPath path1 paint1 EvenOdd\n";

        DisplayList list = DisplayListTextReader.Read(text);

        Assert.AreEqual(text, DisplayListTextWriter.ToText(list));
        var paint = (SweepGradientPaint)list.Resources[list.Commands[0].AsFillPath().Paint];
        Assert.AreEqual(new PointF(50f, 50f), paint.Center);
        Assert.AreEqual(0.25f, paint.StartAngle);
        Assert.AreEqual(6.2832f, paint.EndAngle, 1f / 4096f);
        Assert.AreEqual(3, paint.Stops.Count);
        Assert.AreEqual(ExtendMode.Repeat, paint.Extend);
        Assert.AreEqual(GradientSpace.LinearSrgb, paint.Space);
        Assert.AreEqual(AlphaInterpolation.Straight, paint.AlphaInterpolation);
        Assert.AreEqual(new Matrix3x2(1f, 0.25f, -0.25f, 1f, 3f, 4f), paint.Transform);
    }

    [TestMethod]
    public void SweepGradient_BuiltAndReadBack_IsStructurallyEqualAndHasTheSameHash()
    {
        DisplayList built = SceneWith(
            new SweepGradientPaint(
                new PointF(12.5f, -3f),
                -1f,
                7.5f,
                Stops(),
                ExtendMode.Repeat,
                GradientSpace.LinearSrgb,
                AlphaInterpolation.Straight,
                new Matrix3x2(2f, 0f, 0f, 0.5f, 1f, 1f)));

        DisplayList read = DisplayListTextReader.Read(DisplayListTextWriter.ToText(built));

        Assert.IsNull(DisplayListComparer.FindFirstDifference(built, read));
        Assert.AreEqual(built.ContentHash, read.ContentHash);
        Assert.AreEqual(DisplayListTextWriter.ToText(built), DisplayListTextWriter.ToText(read));
    }

    [TestMethod]
    public void LayerPerCompositeOperator_ReadFromItsText_HasTheOperatorOfItsName()
    {
        // Each name of the grammar is read to its operator: a hand-written text, one layer per name, one command index per operator.
        var text = new System.Text.StringBuilder(Header);
        foreach ((string name, CompositeOperator _) in s_operators)
        {
            text.Append("PushLayer opacity 0.5 composite ").Append(name).Append('\n').Append("PopLayer\n");
        }

        DisplayList list = DisplayListTextReader.Read(text.ToString());

        Assert.AreEqual(2 * s_operators.Length, list.CommandCount);
        for (int i = 0; i < s_operators.Length; i++)
        {
            Command command = list.Commands[2 * i];
            Assert.AreEqual(Opcode.PushLayer, command.Opcode);
            Assert.AreEqual(s_operators[i].Value, command.AsPushLayer(list.Payloads).Parameters.Composite, s_operators[i].Name);
            Assert.AreEqual(0.5f, command.AsPushLayer(list.Payloads).Parameters.Opacity);
        }
    }

    [TestMethod]
    public void LayerPerCompositeOperator_BuiltWrittenAndReadBack_IsStructurallyEqual()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Square());
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        foreach ((string _, CompositeOperator op) in s_operators)
        {
            using (builder.Layer(new LayerParams(0.75f, BlendMode.Overlay, op == CompositeOperator.Xor, composite: op)))
            {
                builder.FillPath(path, paint);
            }
        }

        DisplayList built = builder.Build();
        string text = DisplayListTextWriter.ToText(built);
        DisplayList read = DisplayListTextReader.Read(text);

        Assert.AreEqual(text, DisplayListTextWriter.ToText(read));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(built, read));
        Assert.AreEqual(built.ContentHash, read.ContentHash);
        foreach ((string name, CompositeOperator op) in s_operators)
        {
            // The text names every operator, except that the default is omitted.
            Assert.AreEqual(op != CompositeOperator.SourceOver, text.Contains(" composite " + name, StringComparison.Ordinal), name);
        }
    }

    [TestMethod]
    public void SweepGradientInsideALayerWithAnOperator_RoundTrips()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Square());
        PaintId sweep = builder.AddPaint(new SweepGradientPaint(new PointF(5f, 5f), 0f, 3.1416f, Stops(), ExtendMode.Reflect));
        foreach ((string _, CompositeOperator op) in s_operators)
        {
            using (builder.Layer(new LayerParams(1f, composite: op)))
            {
                builder.FillPath(path, sweep);
            }
        }

        DisplayList built = builder.Build();
        DisplayList read = DisplayListTextReader.Read(DisplayListTextWriter.ToText(built));

        Assert.IsNull(DisplayListComparer.FindFirstDifference(built, read));
        Assert.AreEqual(built.ContentHash, read.ContentHash);
    }

    // ------------------------------------------------------------------ what the reader accepts

    [TestMethod]
    public void Leniency_SweepClausesInAnyOrder_DefaultsRestatedAndHexColors_ReadLikeTheCanonicalText()
    {
        string canonical = Header
            + "PushLayer opacity 0.5 blend Multiply composite DestinationOut isolated\n"
            + "  path1 = M 0 0 L 10 0 L 10 10 Z\n"
            + "  paint1 = SweepGradient center (10 20) startAngle 0.25 endAngle 3 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) extend Repeat\n"
            + "  FillPath path1 paint1 NonZero\n"
            + "PopLayer\n";
        string lenient = Header
            + "path_a = M 0 0 L 10 0 L 10 10 Z\n"
            + "paint_s = SweepGradient endAngle 3.0 stop 1 #0000ff startAngle 0.25 space Srgb stop 0 #ff0000 alpha Premultiplied center (10 20) extend Repeat\n"
            + "PushLayer opacity 0.5 isolated composite DestinationOut blend Multiply\n"
            + "\tFillPath path_a paint_s NonZero\n"
            + "PopLayer\n";

        DisplayList list = DisplayListTextReader.Read(lenient);

        Assert.AreEqual(canonical, DisplayListTextWriter.ToText(list));
    }

    [TestMethod]
    public void Leniency_CompositeSourceOverRestated_ReadsLikeTheDefault()
    {
        string canonical = Header + "PushLayer opacity 1 blend Darken\nPopLayer\n";
        string restated = Header + "PushLayer opacity 1 composite SourceOver blend Darken\nPopLayer\n";

        DisplayList list = DisplayListTextReader.Read(restated);

        Assert.AreEqual(canonical, DisplayListTextWriter.ToText(list));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(list, DisplayListTextReader.Read(canonical)));
    }

    [TestMethod]
    public void Leniency_SweepAnglesOutsideOneTurn_AreKeptAsWritten()
    {
        // The angles may lie outside [0, 2 pi) and the start may be larger than the end (the paint stores any finite angles).
        string text = Header
            + "path1 = " + SquarePath + "\n"
            + "paint1 = SweepGradient center (0 0) startAngle 12.5 endAngle -7 stop 0 rgba(1 0 0 1)\n"
            + "FillPath path1 paint1 NonZero\n";

        DisplayList list = DisplayListTextReader.Read(text);

        Assert.AreEqual(text, DisplayListTextWriter.ToText(list));
        var paint = (SweepGradientPaint)list.Resources[list.Commands[0].AsFillPath().Paint];
        Assert.AreEqual(12.5f, paint.StartAngle);
        Assert.AreEqual(-7f, paint.EndAngle);
        Assert.AreEqual(1, paint.Stops.Count);
    }

    // ------------------------------------------------------------------ errors with their line and column

    [TestMethod]
    public void Sweep_WithoutStartAngle_IsReportedAtThePaintKind()
    {
        DisplayListTextException error = Fails(Header + "paint1 = SweepGradient center (0 0) endAngle 1 stop 0 rgba(1 0 0 1)\n", 5, 10);

        StringAssert.Contains(error.Detail, "startAngle");
    }

    [TestMethod]
    public void Sweep_WithoutEndAngle_IsReportedAtThePaintKind()
    {
        DisplayListTextException error = Fails(Header + "paint1 = SweepGradient center (0 0) startAngle 1 stop 0 rgba(1 0 0 1)\n", 5, 10);

        StringAssert.Contains(error.Detail, "endAngle");
    }

    [TestMethod]
    public void Sweep_WithoutCenter_IsReportedAtThePaintKind()
    {
        DisplayListTextException error = Fails(Header + "paint1 = SweepGradient startAngle 0 endAngle 1 stop 0 rgba(1 0 0 1)\n", 5, 10);

        StringAssert.Contains(error.Detail, "center");
    }

    [TestMethod]
    public void Sweep_WithoutStop_IsReportedAtThePaintKind()
    {
        DisplayListTextException error = Fails(Header + "paint1 = SweepGradient center (0 0) startAngle 0 endAngle 1\n", 5, 10);

        StringAssert.Contains(error.Detail, "needs at least one 'stop'");
    }

    [TestMethod]
    public void Sweep_WithAClauseGivenTwice_IsReportedAtTheSecondClause()
    {
        // "paint1 = SweepGradient center (0 0) startAngle 0 " is 49 characters, so the second startAngle starts at column 50.
        DisplayListTextException error = Fails(
            Header + "paint1 = SweepGradient center (0 0) startAngle 0 startAngle 1 endAngle 2 stop 0 rgba(1 0 0 1)\n", 5, 50);

        Assert.AreEqual("'startAngle' is given twice", error.Detail);
    }

    [TestMethod]
    public void Sweep_WithAClauseOfAnotherGradient_IsReportedAtTheClause()
    {
        // "paint1 = SweepGradient center (0 0) startAngle 0 endAngle 1 " is 60 characters.
        DisplayListTextException error = Fails(
            Header + "paint1 = SweepGradient center (0 0) startAngle 0 endAngle 1 radius 5 stop 0 rgba(1 0 0 1)\n", 5, 61);

        StringAssert.Contains(error.Detail, "radius");
    }

    [TestMethod]
    public void Sweep_WithAnAngleThatIsNotAFloat_IsReportedAtTheNumber()
    {
        // The number starts at column 48 ("paint1 = SweepGradient center (0 0) startAngle " is 47 characters).
        DisplayListTextException error = Fails(
            Header + "paint1 = SweepGradient center (0 0) startAngle 1e40 endAngle 1 stop 0 rgba(1 0 0 1)\n", 5, 48);

        StringAssert.Contains(error.Detail, "1e40");
    }

    [TestMethod]
    public void Composite_WithAnUnknownName_IsReportedAtTheName()
    {
        // "PushLayer opacity 1 composite " is 30 characters.
        DisplayListTextException error = Fails(Header + "PushLayer opacity 1 composite Overlay\nPopLayer\n", 5, 31);

        StringAssert.Contains(error.Detail, "Overlay");
        StringAssert.Contains(error.Detail, "composite operator");
    }

    [TestMethod]
    public void Composite_ReadsNamesCaseSensitively_AndNotTheNamesOfBlendModes()
    {
        Fails(Header + "PushLayer opacity 1 composite xor\nPopLayer\n", 5, 31);
        Fails(Header + "PushLayer opacity 1 composite Multiply\nPopLayer\n", 5, 31);
        Fails(Header + "PushLayer opacity 1 composite 3\nPopLayer\n", 5, 31);
        // "PushLayer opacity 1 blend " is 26 characters: a composite operator is not a blend mode.
        Fails(Header + "PushLayer opacity 1 blend Xor\nPopLayer\n", 5, 27);
    }

    [TestMethod]
    public void Composite_GivenTwice_IsReportedAtTheSecondClause()
    {
        // "PushLayer opacity 1 composite Xor " is 34 characters.
        DisplayListTextException error = Fails(Header + "PushLayer opacity 1 composite Xor composite Clear\nPopLayer\n", 5, 35);

        Assert.AreEqual("'composite' is given twice", error.Detail);
    }

    [TestMethod]
    public void Composite_WithoutAName_IsReportedOnItsLine()
    {
        Fails(Header + "PushLayer opacity 1 composite\nPopLayer\n", 5, -1);
    }

    // ------------------------------------------------------------------ the comparer sees every field

    [TestMethod]
    public void Comparer_ReportsEveryFieldOfASweepGradient()
    {
        (string Name, SweepGradientPaint Changed, string Field, string Left, string Right)[] cases =
        [
            ("center", Sweep(centerX: 51f), "paint.center", "(50 50)", "(51 50)"),
            ("start angle", Sweep(start: 0.5f), "paint.startAngle", "0", "0.5"),
            ("end angle", Sweep(end: 3f), "paint.endAngle", "6.2832", "3"),
            ("stop color", Sweep(lastStop: s_red), "paint.stops[1].color", "rgba(0 0 1 1)", "rgba(1 0 0 1)"),
            ("extend", Sweep(extend: ExtendMode.Repeat), "paint.extend", "Pad", "Repeat"),
            ("space", Sweep(space: GradientSpace.LinearSrgb), "paint.space", "Srgb", "LinearSrgb"),
            ("alpha", Sweep(alpha: AlphaInterpolation.Straight), "paint.alphaInterpolation", "Premultiplied", "Straight"),
            ("transform", Sweep(transform: Matrix3x2.CreateTranslation(5f, 6f)), "paint.transform", "[1 0 0 1 0 0]", "[1 0 0 1 5 6]"),
        ];
        DisplayList baseline = SceneWith(Sweep());

        foreach ((string name, SweepGradientPaint changed, string field, string left, string right) in cases)
        {
            DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(baseline, SceneWith(changed));

            Assert.IsNotNull(difference, name);
            Assert.AreEqual("#0", difference.ScopePath, name);
            Assert.AreEqual(field, difference.Field, name);
            Assert.AreEqual(left, difference.LeftValue, name);
            Assert.AreEqual(right, difference.RightValue, name);
        }
    }

    [TestMethod]
    public void Comparer_ReportsASweepGradientAgainstAnotherKindOfPaint()
    {
        DisplayList sweep = SceneWith(Sweep());
        DisplayList linear = SceneWith(new LinearGradientPaint(new PointF(0f, 0f), new PointF(10f, 0f), Stops()));

        Assert.IsNotNull(DisplayListComparer.FindFirstDifference(sweep, linear));
        Assert.IsNotNull(DisplayListComparer.FindFirstDifference(linear, sweep));
    }

    [TestMethod]
    public void Comparer_IgnoresAngleChangesBelowTheStepOfTheText()
    {
        DisplayList a = SceneWith(Sweep(start: 1f));
        DisplayList b = SceneWith(Sweep(start: 1f + (1f / 16384f)));

        Assert.IsNull(DisplayListComparer.FindFirstDifference(a, b));
        Assert.AreEqual(a.ContentHash, b.ContentHash);
    }

    [TestMethod]
    public void Comparer_ReportsADifferingCompositeOperator_WithTheLayerAndTheField()
    {
        DisplayList a = LayerScene(CompositeOperator.SourceOver);
        DisplayList b = LayerScene(CompositeOperator.DestinationAtop);

        DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(a, b);

        Assert.IsNotNull(difference);
        Assert.AreEqual("#0", difference.ScopePath);
        Assert.AreEqual(0, difference.CommandIndex);
        Assert.AreEqual("layer.composite", difference.Field);
        Assert.AreEqual("SourceOver", difference.LeftValue);
        Assert.AreEqual("DestinationAtop", difference.RightValue);
        Assert.AreEqual("#0: layer.composite differs: SourceOver and DestinationAtop", difference.ToString());
    }

    [TestMethod]
    public void Comparer_FindsEveryPairOfOperatorsDifferent_AndEveryOperatorEqualToItself()
    {
        foreach ((string leftName, CompositeOperator left) in s_operators)
        {
            foreach ((string rightName, CompositeOperator right) in s_operators)
            {
                DisplayListDifference? difference = DisplayListComparer.FindFirstDifference(LayerScene(left), LayerScene(right));

                if (left == right)
                {
                    Assert.IsNull(difference, leftName);
                }
                else
                {
                    Assert.IsNotNull(difference, leftName + " and " + rightName);
                    Assert.AreEqual("layer.composite", difference.Field);
                    Assert.AreEqual(leftName, difference.LeftValue);
                    Assert.AreEqual(rightName, difference.RightValue);
                }
            }
        }
    }

    // ------------------------------------------------------------------ the content hash sees every field

    [TestMethod]
    public void Hash_DiffersForEveryCompositeOperator_AndIsStableForTheSameOne()
    {
        var seen = new HashSet<UInt128>();
        foreach ((string name, CompositeOperator op) in s_operators)
        {
            UInt128 hash = LayerScene(op).ContentHash;

            Assert.IsTrue(seen.Add(hash), "The hash of " + name + " is the hash of an earlier operator.");
            Assert.AreEqual(hash, LayerScene(op).ContentHash, name);
        }

        Assert.AreEqual(s_operators.Length, seen.Count);
    }

    [TestMethod]
    public void Hash_DiffersForEveryFieldOfASweepGradient()
    {
        SweepGradientPaint[] variants =
        [
            Sweep(),
            Sweep(centerX: 51f),
            Sweep(start: 0.5f),
            Sweep(end: 3f),
            Sweep(lastStop: s_red),
            Sweep(extend: ExtendMode.Repeat),
            Sweep(extend: ExtendMode.Reflect),
            Sweep(space: GradientSpace.LinearSrgb),
            Sweep(alpha: AlphaInterpolation.Straight),
            Sweep(transform: Matrix3x2.CreateTranslation(5f, 6f)),
        ];
        var seen = new HashSet<UInt128>();

        for (int i = 0; i < variants.Length; i++)
        {
            Assert.IsTrue(seen.Add(SceneWith(variants[i]).ContentHash), "Variant " + i + " has the hash of an earlier variant.");
        }

        Assert.AreEqual(variants.Length, seen.Count);
    }

    // ------------------------------------------------------------------ helpers

    private static DisplayListTextException Fails(string text, int line, int column)
    {
        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(() => DisplayListTextReader.Read(text));
        Assert.AreEqual(line, error.Line, error.Message);
        if (column >= 0)
        {
            Assert.AreEqual(column, error.Column, error.Message);
        }

        return error;
    }

    private static Path Square()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(10f, 0f))
            .LineTo(new Vector2(10f, 10f))
            .LineTo(new Vector2(0f, 10f))
            .Close()
            .ToPath();
    }

    private static GradientStops Stops()
    {
        return GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
    }

    private static SweepGradientPaint Sweep(
        float centerX = 50f,
        float start = 0f,
        float end = 6.2832f,
        ColorF? lastStop = null,
        ExtendMode extend = ExtendMode.Pad,
        GradientSpace space = GradientSpace.Srgb,
        AlphaInterpolation alpha = AlphaInterpolation.Premultiplied,
        Matrix3x2? transform = null)
    {
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, lastStop ?? s_blue)]);
        return new SweepGradientPaint(new PointF(centerX, 50f), start, end, stops, extend, space, alpha, transform);
    }

    // One fill with the paint, directly on the page.
    private static DisplayList SceneWith(Paint paint)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(Square());
        builder.FillPath(path, builder.AddPaint(paint));
        return builder.Build();
    }

    // One empty layer with the operator, so that the layer is the command of index 0.
    private static DisplayList LayerScene(CompositeOperator op)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.PushLayer(new LayerParams(0.5f, composite: op));
        builder.PopLayer();
        return builder.Build();
    }
}
