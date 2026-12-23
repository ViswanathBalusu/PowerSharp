// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.17.01: what a laid-out equation draws, with the font and the sizes of <see cref="MathLayoutTestKit"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-210")]
public sealed class MathSceneBuilderTests
{
    private const int MaxDepth = 64;
    private const float Delta = 0.002f;

    [Requirement("RR-TXT-017")]
    [TestMethod]
    [Requirement("RR-MTH-001")]
    [Requirement("RR-MTH-002")]
    public void AFraction_IsTwoGlyphRunsAndARectangle()
    {
        List<MathDrawing> drawings = MathSceneBuilder.GetDrawings(Kit().Layout(true, Fraction(Run("a"), Run("b"))));

        GlyphRun[] runs = [.. drawings.Where(static item => item.Glyphs is not null).Select(static item => item.Glyphs!)];
        Assert.HasCount(2, runs);
        Assert.HasCount(3, drawings);
        Assert.AreEqual(((uint)A, 10f), (runs[0].GlyphIds[0], runs[0].EmSize));
        Assert.AreEqual(0.4f, runs[0].Origin.X, Delta);
        Assert.AreEqual(-6, runs[0].Origin.Y, Delta);
        RectangleF rule = drawings.Single(static item => item.Path is not null).Path!.Bounds;
        Assert.AreEqual(4.6f, rule.Width, Delta);
        Assert.AreEqual(0.4f, rule.Height, Delta);
        Assert.AreEqual(-2.7f, rule.Y, Delta);
    }

    /// <summary>The spaces of a math run are in the advances of its glyph run, so the letters stay one text. Every math run has its own formatting.</summary>
    [TestMethod]
    public void NeighboringAtoms_FormOneRun()
    {
        GlyphRun run = MathSceneBuilder.GetDrawings(Kit().Layout(true, Run("a+b"))).Single().Glyphs!;

        CollectionAssert.AreEqual(new uint[] { A, Plus, B }, run.GlyphIds.ToArray());
        Assert.AreEqual(3.8f + Medium, run.Positions.Advances[0], Delta);
        Assert.AreEqual(4.4f + Medium, run.Positions.Advances[1], Delta);
        Assert.AreEqual(4.6f, run.Positions.Advances[2], Delta);
    }

    [TestMethod]
    [Requirement("RR-MTH-003")]
    public void AnAssembly_IsARunOfItsOwnAroundOneCharacter()
    {
        var kit = new MathLayoutTestKit
        {
            Characters = { ['('] = 1 },
            Vertical = { [1] = [(1, 440)] },
            Assemblies = { [1] = [(1, 0, 100, 440, false), (2, 100, 100, 480, true), (3, 100, 0, 520, false)] },
            Constants = { [MathConstant.FractionNumeratorDisplayStyleShiftUp] = 900 },
        };
        MathDelimiter node = new() { EndCharacter = string.Empty };
        node.Arguments[0].Add(Fraction(Run("a"), Run("b")));

        GlyphRun run = MathSceneBuilder.GetDrawings(kit.Layout(true, node))[0].Glyphs!;

        Assert.IsGreaterThan(1, run.GlyphCount);
        Assert.AreEqual("(", run.SourceText);
        Assert.IsTrue(run.Positions.Offsets.ToArray().Skip(1).All(static offset => offset.Y < 0));
    }

    [TestMethod]
    [Requirement("RR-MTH-003")]
    public void ASynthesizedShape_IsAPath()
    {
        MathDelimiter node = new() { BeginCharacter = "[", EndCharacter = string.Empty };
        node.Arguments[0].Add(Fraction(Run("a"), Run("b")));
        MathLayoutTestKit kit = Kit();
        kit.Characters['['] = 1;

        MathDrawing drawing = MathSceneBuilder.GetDrawings(kit.Layout(true, node))[0];

        Assert.IsNull(drawing.Glyphs);
        Assert.IsGreaterThan(8, drawing.Path!.Bounds.Height);
    }

    /// <summary>Letters have the fill and outline of their run, and the bar those of the control properties of the fraction.</summary>
    [TestMethod]
    [Requirement("RR-MTH-004")]
    public void Drawings_HaveTheFormattingOfTheirPart()
    {
        using TestSceneEnvironment scene = MathScene.New(new MathScene.OneFace(Kit().NewFace()));
        MathRun red = Run("a");
        red.GetOrCreateDrawingProperties().Fill = Fill.Solid(ColorSpec.FromHex("FF0000"));
        red.GetOrCreateDrawingProperties().Outline = new LineProperties(new Length(25_400), fill: Fill.Solid(ColorSpec.FromHex("00FF00")));
        MathFraction fraction = Fraction(red, Run("b"));
        fraction.ControlProperties!.Fill = Fill.Solid(ColorSpec.FromHex("0000FF"));
        _ = MathScene.Add(scene, Zone(fraction));

        ScenePage page = scene.BuildSlide(0);

        DrawGlyphRunView[] draws = [.. page.Commands(Opcode.DrawGlyphRun).Select(command => command.AsDrawGlyphRun(page.DisplayList.Payloads))];
        Assert.HasCount(2, draws);
        Paint first = page.DisplayList.Resources.Paints[draws[0].FillPaint!.Value];
        Paint bar = page.DisplayList.Resources.Paints[page.Commands(Opcode.FillPath).Single().AsFillPath().Paint];
        Assert.AreEqual(1, ((SolidPaint)first).Color.R, Delta);
        Assert.AreEqual(0, ((SolidPaint)first).Color.B, Delta);
        Assert.AreEqual(1, ((SolidPaint)bar).Color.B, Delta);
        Assert.IsNotNull(draws[0].StrokePaint);
        Assert.IsNull(draws[1].StrokePaint);
    }

    /// <summary>The equation stands on the baseline of its line: at 18 pt the numerator is 1.8 times what it is at 10 pt.</summary>
    [TestMethod]
    public void AnEquation_IsDrawnWhereItsLineIs()
    {
        using TestSceneEnvironment scene = MathScene.New(new MathScene.OneFace(Kit().NewFace()));
        _ = MathScene.Add(scene, Zone(Run("a")));

        ScenePage page = scene.BuildSlide(0);

        var run = (GlyphRun)page.DisplayList.Resources.GlyphRuns[page.Commands(Opcode.DrawGlyphRun).Single().AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun];
        Assert.AreEqual(18, run.EmSize, Delta);
        Assert.AreEqual((0f, 0f), (run.Origin.X, run.Origin.Y));
    }

    [TestMethod]
    public void WithoutARenderer_NothingIsDrawn()
    {
        using TestSceneEnvironment scene = MathScene.New(new MathScene.OneFace(Kit().NewFace()));
        _ = MathScene.Add(scene, Zone(Run("a")));

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Contributors = SceneContributors.Default with { Math = null } });

        Assert.IsEmpty(page.Commands(Opcode.DrawGlyphRun));
    }

    /// <summary>A renderer of a host that throws or leaves a scope open does not spoil the page: nothing of it is drawn, the rest is.</summary>
    [TestMethod]
    [Requirement("FR-SCN-512")]
    [DataRow(false, false, 1)]
    [DataRow(true, false, 0)]
    [DataRow(false, true, 0)]
    public void AnotherRenderer_IsKeptApart(bool throws, bool leavesScopeOpen, int lists)
    {
        using TestSceneEnvironment scene = MathScene.New(new MathScene.OneFace(Kit().NewFace()));
        _ = MathScene.Add(scene, Zone(Run("a")));

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Contributors = SceneContributors.Default with { Math = new HostRenderer(throws, leavesScopeOpen) } });

        Assert.HasCount(lists, page.Commands(Opcode.DrawList).ToArray());
        Assert.IsEmpty(page.Commands(Opcode.DrawGlyphRun));
    }

    /// <summary>The model allows 64 levels; each structure is laid out and drawn at that depth in time that grows with the size.</summary>
    [TestMethod]
    [Timeout(20_000, CooperativeCancellation = true)]
    [Requirement("FR-MTH-194")]
    [DataRow("fraction")]
    [DataRow("radical")]
    [DataRow("script")]
    [DataRow("delimiter")]
    [DataRow("matrix")]
    [DataRow("array")]
    [DataRow("box")]
    [DataRow("nary")]
    public void TheDeepestNesting_IsDrawn(string kind)
    {
        MathNode node = Run("a");
        for (int i = 0; i < MaxDepth; i++)
        {
            node = Wrap(kind, node);
        }

        List<MathDrawing> drawings = MathSceneBuilder.GetDrawings(Kit().Layout(true, node));

        Assert.Contains(static item => item.Glyphs is { } run && run.GlyphIds.ToArray().Contains((uint)A), drawings);
    }

    [TestMethod]
    [Timeout(20_000, CooperativeCancellation = true)]
    [Requirement("FR-MTH-194")]
    public void HugeEquations_AreDrawn()
    {
        const int Count = 20_000;
        MathZone zone = Zone([.. Enumerable.Range(0, Count).Select(static i => i % 2 == 0 ? (MathNode)Run("a+") : Fraction(Run("a"), Run("b")))]);
        MathLayoutContext context = Kit().NewContext();

        MathLayoutBox box = MathLineBreaker.Layout(context, MathRow.Create(context, zone.Nodes, MathStyleLevel.Display), 300, MathStyleLevel.Display);

        // Every fraction has a bar.
        Assert.HasCount(Count / 2, MathSceneBuilder.GetDrawings(box).Where(static item => item.Path is not null).ToArray());
    }

    private static MathNode Wrap(string kind, MathNode node)
    {
        switch (kind)
        {
            case "fraction":
                return Fraction(node, Run("b"));
            case "radical":
                return With(new MathRadical(), (static r => r.Base, node));
            case "script":
                return With(new MathSuperscript(), (static s => s.Base, Run("b")), (static s => s.Superscript, node));
            case "matrix":
                var matrix = new MathMatrix(2, 2);
                matrix[1, 1].Add(node);
                return matrix;
            case "array":
                var array = new MathEquationArray();
                if (array.Rows.Count == 0)
                {
                    array.InsertRow(0);
                }

                array.Rows[0].Add(node);
                return array;
            case "box":
                return With(new MathBorderBox(), (static b => b.Base, node));
            case "nary":
                return With(new MathNary(), (static n => n.Base, node));
            default:
                var delimiter = new MathDelimiter();
                delimiter.Arguments[0].Add(node);
                return delimiter;
        }
    }

    private static MathLayoutTestKit Kit()
    {
        return new MathLayoutTestKit
        {
            Constants =
            {
                [MathConstant.AxisHeight] = 250,
                [MathConstant.FractionRuleThickness] = 40,
                [MathConstant.FractionNumeratorDisplayStyleShiftUp] = 600,
                [MathConstant.FractionDenominatorDisplayStyleShiftDown] = 700,
            },
        };
    }

    private sealed class HostRenderer(bool throws, bool leavesScopeOpen) : IInlineMathRenderer
    {
        public bool CanRender(MathContent math)
        {
            return true;
        }

        public void Render(MathContent math, SceneContext context, DisplayListBuilder builder)
        {
            if (throws)
            {
                throw new InvalidOperationException("broken");
            }

            if (leavesScopeOpen)
            {
                builder.PushTransform(Matrix3x2.Identity);
            }
        }
    }
}
