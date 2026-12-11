// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Graphics.Tests.Performance;

// The generator behind the performance budget of NFR-DLS-001 (T03.11.01): 40 shapes, 2 images, 500 glyphs in 12 runs, one layer with an
// outer shadow, three transformed groups and an element annotation per shape. The tests pin the counts, prove that the scene is a
// function of the seed alone, and compare a text rendering of the whole display list with a committed snapshot, so any change of
// the generator or of the builder that changes the scene shows up as a diff. The text form here is a private dump of the commands
// and resources (the debug serializer of S03.09 does not exist yet); it moves to DisplayListTextWriter when that lands.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-DLS-001")]
public sealed class TypicalSlideSceneTests
{
    private static readonly int[] s_seeds = [TypicalSlideScene.DefaultSeed, 1, 2, 12345, -7];

    // ------------------------------------------------------------------ counts

    [TestMethod]
    public void Scene_HasTheCountsOfTheTypicalSlide()
    {
        DisplayList list = TypicalSlideScene.Build();

        Dictionary<Opcode, int> opcodes = CountOpcodes(list);
        Assert.AreEqual(TypicalSlideScene.ElementCount, opcodes[Opcode.BeginElement]);
        Assert.AreEqual(TypicalSlideScene.ElementCount, opcodes[Opcode.EndElement]);
        Assert.AreEqual(TypicalSlideScene.ImageCount, opcodes[Opcode.DrawImage]);
        Assert.AreEqual(TypicalSlideScene.GlyphRunCount, opcodes[Opcode.DrawGlyphRun]);
        Assert.AreEqual(TypicalSlideScene.GroupCount, opcodes[Opcode.PushTransform]);
        Assert.AreEqual(TypicalSlideScene.GroupCount, opcodes[Opcode.PopTransform]);
        Assert.AreEqual(1, opcodes[Opcode.PushLayer]);
        Assert.AreEqual(1, opcodes[Opcode.PopLayer]);

        // Solid fills, gradient fills and the translucent fills under every second dashed stroke; the strokes are the dashed ones.
        int fills = TypicalSlideScene.SolidFillShapeCount + TypicalSlideScene.GradientFillShapeCount + (TypicalSlideScene.DashedStrokeShapeCount / 2);
        Assert.AreEqual(fills, opcodes[Opcode.FillPath]);
        Assert.AreEqual(TypicalSlideScene.DashedStrokeShapeCount, opcodes[Opcode.StrokePath]);
        Assert.AreEqual(0, list.DroppedCommandCount, "No command of the scene may be a no-op that the builder drops.");
        Assert.IsTrue(list.HasCommandBounds);
    }

    [TestMethod]
    public void Scene_HasTwoImagesAnd500GlyphsIn12Runs()
    {
        DisplayList list = TypicalSlideScene.Build();

        Assert.AreEqual(TypicalSlideScene.ImageCount, list.Resources.ImageCount);
        Assert.AreEqual(TypicalSlideScene.GlyphRunCount, list.Resources.GlyphRunCount);
        int glyphs = 0;
        for (int i = 0; i < list.Resources.GlyphRunCount; i++)
        {
            var run = (GlyphRun)list.Resources[new GlyphRunId(i)];
            Assert.AreEqual(TypicalSlideScene.RunLengths[i], run.GlyphCount, $"Run {i}");
            Assert.AreEqual(run.GlyphCount, run.SourceText.Length, $"Run {i}");
            Assert.AreSame(BoxGlyphFontFace.Default, run.Face, $"Run {i} must use the box-glyph face.");
            glyphs += run.GlyphCount;
        }

        Assert.AreEqual(TypicalSlideScene.GlyphCount, glyphs);
        Assert.AreEqual(500, glyphs);
        Assert.AreEqual(500, TypicalSlideScene.RunLengths.ToArray().Sum());
        Assert.AreEqual(TypicalSlideScene.GlyphRunCount, TypicalSlideScene.RunLengths.Length);
    }

    [TestMethod]
    public void Scene_HasSolidAndGradientFillsAndDashedStrokes()
    {
        DisplayList list = TypicalSlideScene.Build();

        var kinds = new Dictionary<PaintKind, int>();
        foreach (Paint paint in list.Resources.Paints.AsSpan())
        {
            kinds[paint.Kind] = kinds.GetValueOrDefault(paint.Kind) + 1;
        }

        Assert.AreEqual(3, kinds[PaintKind.LinearGradient]);
        Assert.AreEqual(3, kinds[PaintKind.RadialGradient]);
        Assert.AreEqual(1, kinds[PaintKind.RectGradient]);
        Assert.AreEqual(1, kinds[PaintKind.ShapeGradient]);
        Assert.AreEqual(TypicalSlideScene.GradientFillShapeCount, kinds[PaintKind.LinearGradient] + kinds[PaintKind.RadialGradient] + kinds[PaintKind.RectGradient] + kinds[PaintKind.ShapeGradient]);
        Assert.IsGreaterThanOrEqualTo(TypicalSlideScene.SolidFillShapeCount, kinds[PaintKind.Solid]);

        int dashed = 0;
        foreach (StrokeStyle stroke in list.Resources.Strokes.AsSpan())
        {
            Assert.IsTrue(stroke.IsDashed, "Every stroke of the slide is dashed.");
            dashed++;
        }

        Assert.AreEqual(TypicalSlideScene.DashedStrokeShapeCount, dashed);
    }

    [TestMethod]
    public void Scene_HasOneIsolatedLayerWithAnOuterShadow()
    {
        DisplayList list = TypicalSlideScene.Build();

        int layers = 0;
        for (int i = 0; i < list.CommandCount; i++)
        {
            if (list.Commands[i].Opcode != Opcode.PushLayer)
            {
                continue;
            }

            layers++;
            LayerParams parameters = list.Commands[i].AsPushLayer(list.Payloads).Parameters;
            Assert.IsTrue(parameters.Isolated);
            Assert.IsNotNull(parameters.Effects);
            Assert.AreEqual(1, parameters.Effects.Count);
            Assert.IsInstanceOfType<OuterShadowEffect>(parameters.Effects[0]);
            Assert.IsFalse(parameters.IsPassThrough);
        }

        Assert.AreEqual(1, layers);
    }

    [TestMethod]
    public void Scene_AnnotatesEveryShapeAndGroupWithABoundedElement()
    {
        DisplayList list = TypicalSlideScene.Build();

        ElementIndex elements = list.Elements;
        Assert.AreEqual(TypicalSlideScene.ElementCount, elements.Count);
        Assert.IsTrue(elements.HasBounds);
        int groups = 0;
        int topLevelShapes = 0;
        int groupedShapes = 0;
        foreach (ElementEntry entry in elements.Entries)
        {
            Assert.IsTrue(entry.HasBounds, entry.Ref);
            Assert.IsTrue(entry.Ref.StartsWith(TypicalSlideScene.SlideRef + "/", StringComparison.Ordinal), entry.Ref);
            if (entry.Ref.Contains("/shape:", StringComparison.Ordinal))
            {
                if (entry.Depth == 0)
                {
                    topLevelShapes++;
                }
                else
                {
                    groupedShapes++;
                    Assert.AreEqual(1, entry.Depth, entry.Ref);
                    Assert.IsGreaterThanOrEqualTo(0, entry.ParentIndex, entry.Ref);
                }
            }
            else
            {
                groups++;
                Assert.AreEqual(0, entry.Depth, entry.Ref);
            }
        }

        Assert.AreEqual(TypicalSlideScene.GroupCount, groups);
        Assert.AreEqual(6, topLevelShapes);
        Assert.AreEqual(TypicalSlideScene.ShapeCount - 6, groupedShapes);
        for (int number = 1; number <= TypicalSlideScene.ShapeCount; number++)
        {
            Assert.AreEqual(1, CountShapes(elements, number), $"shape:{number} must be annotated exactly once.");
        }
    }

    [TestMethod]
    public void Scene_HasTheSameCountsForEverySeed()
    {
        foreach (int seed in s_seeds)
        {
            DisplayList list = TypicalSlideScene.Build(seed);

            Dictionary<Opcode, int> opcodes = CountOpcodes(list);
            Assert.AreEqual(TypicalSlideScene.ElementCount, list.Elements.Count, $"seed {seed}");
            Assert.AreEqual(TypicalSlideScene.ImageCount, opcodes[Opcode.DrawImage], $"seed {seed}");
            Assert.AreEqual(TypicalSlideScene.GlyphRunCount, opcodes[Opcode.DrawGlyphRun], $"seed {seed}");
            Assert.AreEqual(TypicalSlideScene.DashedStrokeShapeCount, opcodes[Opcode.StrokePath], $"seed {seed}");
            Assert.AreEqual(0, list.DroppedCommandCount, $"seed {seed}");
        }
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    public void Scene_IsAFunctionOfTheSeed()
    {
        string first = Dump(TypicalSlideScene.Build());
        string second = Dump(TypicalSlideScene.Build());
        string other = Dump(TypicalSlideScene.Build(TypicalSlideScene.DefaultSeed + 1));

        Assert.AreEqual(first, second);
        Assert.AreNotEqual(first, other, "A different seed must change the scene.");
        Assert.AreEqual(Dump(TypicalSlideScene.Build()), first, "The default seed is DefaultSeed.");
        Assert.AreEqual(first, Dump(TypicalSlideScene.Build(TypicalSlideScene.DefaultSeed)));
    }

    [TestMethod]
    public void Generate_IntoAUsedBuilder_Throws()
    {
        DisplayListBuilder builder = TypicalSlideScene.CreateBuilder();
        TypicalSlideScene.Generate(builder);

        Assert.ThrowsExactly<ArgumentException>(() => TypicalSlideScene.Generate(builder));
        Assert.ThrowsExactly<ArgumentNullException>(() => TypicalSlideScene.Generate(null!));

        builder.PushTransform(System.Numerics.Matrix3x2.Identity);
        Assert.ThrowsExactly<ArgumentException>(() => TypicalSlideScene.Generate(builder));
    }

    [TestMethod]
    public void Scene_PageMatchesTheSlide()
    {
        DisplayList list = TypicalSlideScene.Build();

        Assert.AreEqual(new SizeF(960f, 540f), list.PageSize);
        Assert.AreEqual(TypicalSlideScene.Info, list.Info);
        Assert.IsNotNull(list.Background);
    }

    // ------------------------------------------------------------------ snapshot

    [TestMethod]
    public void Scene_MatchesTheCommittedSnapshot()
    {
        Snapshot.Match(Dump(TypicalSlideScene.Build()));
    }

    // ------------------------------------------------------------------ helpers

    private static int CountShapes(ElementIndex elements, int number)
    {
        int count = 0;
        string suffix = string.Create(CultureInfo.InvariantCulture, $"/shape:{number}");
        foreach (ElementEntry entry in elements.Entries)
        {
            if (entry.Ref.EndsWith(suffix, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static Dictionary<Opcode, int> CountOpcodes(DisplayList list)
    {
        var counts = new Dictionary<Opcode, int>();
        foreach (Command command in list.Commands)
        {
            counts[command.Opcode] = counts.GetValueOrDefault(command.Opcode) + 1;
        }

        return counts;
    }

    private static string Number(float value)
    {
        // Adding +0 turns -0 into +0; three decimals are enough to see any change of the scene and hide nothing that the scene computes.
        return (value + 0f).ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string Rect(RectangleF rect)
    {
        return string.Create(CultureInfo.InvariantCulture, $"[{Number(rect.X)} {Number(rect.Y)} {Number(rect.Width)} {Number(rect.Height)}]");
    }

    // A stable text form of the whole list: the page, the resources by index, then one line per command with the page-space bounds.
    private static string Dump(DisplayList list)
    {
        var text = new StringBuilder();
        text.Append("page ").Append(list.Info.ToString()).Append(' ').Append(Number(list.PageSize.Width)).Append(" x ").Append(Number(list.PageSize.Height)).Append(" pt\n");
        text.Append(CultureInfo.InvariantCulture, $"commands {list.CommandCount}, dropped {list.DroppedCommandCount}\n");
        text.Append(CultureInfo.InvariantCulture, $"resources: {list.Resources.PathCount} paths, {list.Resources.PaintCount} paints, {list.Resources.StrokeCount} strokes, {list.Resources.ImageCount} images, {list.Resources.GlyphRunCount} glyph runs\n");
        for (int i = 0; i < list.Resources.PaintCount; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"paint {i}: {list.Resources[new PaintId(i)]}\n");
        }

        for (int i = 0; i < list.Resources.StrokeCount; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"stroke {i}: {list.Resources[new StrokeId(i)]}\n");
        }

        for (int i = 0; i < list.Resources.ImageCount; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"image {i}: {list.Resources[new ImageId(i)]}\n");
        }

        for (int i = 0; i < list.Resources.GlyphRunCount; i++)
        {
            var run = (GlyphRun)list.Resources[new GlyphRunId(i)];
            text.Append(CultureInfo.InvariantCulture, $"glyph run {i}: {run.GlyphCount} glyphs at ({Number(run.Origin.X)}, {Number(run.Origin.Y)}) {Number(run.EmSize)} pt \"{run.SourceText}\"\n");
        }

        text.Append("elements:\n").Append(list.Elements.ToDebugText());
        if (text[^1] != '\n')
        {
            text.Append('\n');
        }

        text.Append("commands:\n");
        int depth = 0;
        for (int i = 0; i < list.CommandCount; i++)
        {
            Command command = list.Commands[i];
            if (IsClosing(command.Opcode))
            {
                depth--;
            }

            text.Append(CultureInfo.InvariantCulture, $"{i,4} ").Append(' ', depth * 2).Append(Describe(list, command));
            text.Append(" bounds ").Append(Rect(list.GetCommandBounds(i))).Append('\n');
            if (IsOpening(command.Opcode))
            {
                depth++;
            }
        }

        Assert.AreEqual(0, depth);
        return text.ToString();
    }

    private static bool IsOpening(Opcode opcode)
    {
        return opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement;
    }

    private static bool IsClosing(Opcode opcode)
    {
        return opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement;
    }

    private static string Describe(DisplayList list, Command command)
    {
        switch (command.Opcode)
        {
            case Opcode.BeginElement:
                return "BeginElement " + command.AsBeginElement(list.Payloads).ElementRef;
            case Opcode.PushTransform:
                {
                    System.Numerics.Matrix3x2 m = command.AsPushTransform(list.Payloads).Transform;
                    return string.Create(CultureInfo.InvariantCulture, $"PushTransform [{Number(m.M11)} {Number(m.M12)} {Number(m.M21)} {Number(m.M22)} {Number(m.M31)} {Number(m.M32)}]");
                }

            case Opcode.PushLayer:
                {
                    LayerParams p = command.AsPushLayer(list.Payloads).Parameters;
                    string effects = p.Effects is null ? "none" : string.Join("; ", p.Effects);
                    return string.Create(CultureInfo.InvariantCulture, $"PushLayer opacity {Number(p.Opacity)} {p.Blend} isolated {p.Isolated} effects [{effects}]");
                }

            case Opcode.FillPath:
                {
                    FillPathView v = command.AsFillPath();
                    return string.Create(CultureInfo.InvariantCulture, $"FillPath path {v.Path.Index} paint {v.Paint.Index} {v.FillRule}");
                }

            case Opcode.StrokePath:
                {
                    StrokePathView v = command.AsStrokePath();
                    return string.Create(CultureInfo.InvariantCulture, $"StrokePath path {v.Path.Index} stroke {v.Stroke.Index} paint {v.Paint.Index}");
                }

            case Opcode.DrawImage:
                {
                    DrawImageView v = command.AsDrawImage(list.Payloads);
                    System.Numerics.Matrix3x2 m = v.Transform;
                    return string.Create(CultureInfo.InvariantCulture, $"DrawImage image {v.Image.Index} [{Number(m.M11)} {Number(m.M12)} {Number(m.M21)} {Number(m.M22)} {Number(m.M31)} {Number(m.M32)}] {v.Interpolation} opacity {Number(v.Opacity)}");
                }

            case Opcode.DrawGlyphRun:
                {
                    DrawGlyphRunView v = command.AsDrawGlyphRun(list.Payloads);
                    return string.Create(CultureInfo.InvariantCulture, $"DrawGlyphRun run {v.GlyphRun.Index} fill {v.FillPaint?.Index.ToString(CultureInfo.InvariantCulture) ?? "none"}");
                }

            default:
                return command.Opcode.ToString();
        }
    }
}
