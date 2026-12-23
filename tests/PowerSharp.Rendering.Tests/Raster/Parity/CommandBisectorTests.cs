// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using DlPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Parity;

/// <summary>Tests of the search for the command that draws differently, with a planted difference at a known command (T36.07.02; FR-TST-262).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-262")]
public sealed class CommandBisectorTests
{
    // The star is the only path that the fill rule matters for. Below 32 commands every prefix is tried, above them the search halves the list.
    [TestMethod]
    [DataRow(5, 0)]
    [DataRow(5, 4)]
    [DataRow(20, 11)]
    [DataRow(100, 1)]
    [DataRow(100, 64)]
    [DataRow(100, 99)]
    public void PlantedDifference_IsFoundAtItsCommand(int shapes, int star)
    {
        (DisplayList page, int command) = Page(shapes, star, inLayer: false);

        DifferingCommand? found = Find(page, new ChangedEngine { Page = ChangedEngine.SwapFillRules });

        Assert.AreEqual(command, found!.Index);
        Assert.Contains("FillPath", found.Text);
        Assert.Contains("NonZero", found.Text);
        Assert.Contains("= M ", found.Text, "The path that the command uses for the first time belongs to the text.");
    }

    // The prefix ends inside a transform and a layer, which must be closed for it to draw anything.
    [TestMethod]
    public void DifferenceInsideScopes_IsFound()
    {
        (DisplayList page, int command) = Page(6, 3, inLayer: true);

        Assert.AreEqual(command, Find(page, new ChangedEngine { Page = ChangedEngine.SwapFillRules })!.Index);
    }

    [TestMethod]
    public void NoDifference_OrOneOfTheEmptyPage_NamesNoCommand()
    {
        (DisplayList page, _) = Page(5, 2, inLayer: false);

        Assert.IsNull(Find(page, new ChangedEngine()));
        Assert.IsNull(Find(page, new ChangedEngine { Pixels = static (_, _, value) => (byte)(255 - value) }));
    }

    [TestMethod]
    public void EveryPrefixOfEveryConformanceScene_IsBalanced()
    {
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            DisplayList list = ConformanceScenes.Load(info.Name).List;
            for (int count = 0; count <= list.CommandCount; count++)
            {
                DisplayList prefix = DisplayListSlice.Prefix(list, count);
                int depth = 0;
                foreach (Command command in prefix.Commands)
                {
                    string name = command.Opcode.ToString();
                    depth += name.StartsWith("Push", StringComparison.Ordinal) || name.StartsWith("Begin", StringComparison.Ordinal) ? 1
                        : name.StartsWith("Pop", StringComparison.Ordinal) || name.StartsWith("End", StringComparison.Ordinal) ? -1 : 0;
                    Assert.IsGreaterThanOrEqualTo(0, depth, info.Name);
                }

                Assert.AreEqual(0, depth, $"{info.Name}, {count} commands");
            }
        }
    }

    private static DifferingCommand? Find(DisplayList page, ChangedEngine engine)
    {
        using var reference = new RasterParityBackend("managed");
        using var candidate = new RasterParityBackend("changed", null, engine);
        return CommandBisector.FindFirst(page, 48, reference, candidate);
    }

    private static (DisplayList Page, int StarCommand) Page(int shapes, int star, bool inLayer)
    {
        var builder = new DisplayListBuilder(new SizeF(400, 400), background: new ColorF(1, 1, 1, 1));
        if (inLayer)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(5, 5));
            builder.PushLayer(new LayerParams(0.5f));
        }

        int command = -1;
        for (int i = 0; i < shapes; i++)
        {
            float x = i % 10 * 40;
            float y = i / 10 * 40;
            if (i == star)
            {
                command = builder.CommandCount;
            }

            builder.FillPath(builder.AddPath(i == star ? Star(x, y) : Box(x, y)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, i / 255f, 1))));
        }

        if (inLayer)
        {
            builder.PopLayer();
            builder.PopTransform();
        }

        return (builder.Build(), command);
    }

    private static DlPath Box(float x, float y)
    {
        return Polygon(x, y, (0, 0), (30, 0), (30, 30), (0, 30));
    }

    private static DlPath Star(float x, float y)
    {
        return Polygon(x, y, (15, 0), (24, 28), (0, 11), (30, 11), (6, 28));
    }

    private static DlPath Polygon(float x, float y, params (float X, float Y)[] points)
    {
        var builder = new PathBuilder();
        _ = builder.MoveTo(new Vector2(x + points[0].X, y + points[0].Y));
        foreach ((float dx, float dy) in points[1..])
        {
            _ = builder.LineTo(new Vector2(x + dx, y + dy));
        }

        _ = builder.Close();
        return builder.ToPath();
    }
}
