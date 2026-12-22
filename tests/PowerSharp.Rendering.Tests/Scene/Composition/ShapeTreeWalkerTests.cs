// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Rendering.Tests.Scene.Composition;

/// <summary>Groups, order and limits (T24.01.07, FR-SCN-047, 048, 051).</summary>
[TestClass]
public sealed class ShapeTreeWalkerTests
{
    [TestMethod]
    public void Walk_ThreeNestedGroups_DrawInDocumentOrder()
    {
        var log = new List<string>();
        using TestSceneEnvironment scene = NewScene(log);
        ShapeCollection shapes = scene.AddSlide().Shapes.Shapes;
        _ = TestSceneEnvironment.AddBox(shapes, "1");
        for (int depth = 0; depth < 3; depth++)
        {
            GroupShape group = AddGroup(shapes);
            _ = TestSceneEnvironment.AddBox(shapes, $"after {depth}");
            shapes = group.Shapes;
            _ = TestSceneEnvironment.AddBox(shapes, $"in {depth}");
        }

        _ = scene.BuildSlide(0);

        Assert.AreEqual("1, in 0, in 1, in 2, after 2, after 1, after 0", string.Join(", ", log));
    }

    [TestMethod]
    public void Walk_GroupTransform_SurroundsTheChildrenOnly()
    {
        SceneComponents components = TestPart.Boxes with { Transforms = new TestTransforms(_ => Matrix3x2.CreateTranslation(7, 0)) };
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(components) };
        ShapeCollection shapes = scene.AddSlide().Shapes.Shapes;
        _ = TestSceneEnvironment.AddBox(AddGroup(shapes).Shapes, "child");
        _ = TestSceneEnvironment.AddBox(shapes, "sibling");

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "GroupTransform");
    }

    [TestMethod]
    public void Walk_AlternateContent_DrawsTheChoiceInPlace()
    {
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"{0}\" name=\"{1}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"12700\" cy=\"12700\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:sp>";
        string content = Format(50, "before")
            + "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\"><mc:Choice Requires=\"a16\">"
            + Format(51, "choice") + "</mc:Choice><mc:Fallback>" + Format(51, "fallback") + "</mc:Fallback></mc:AlternateContent>"
            + Format(52, "after") + "</p:spTree>";
        using var stream = new MemoryStream();
        stream.Write(MinimalPptx.Transitional());
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open());
            writer.Write(xml.Replace("</p:spTree>", content, StringComparison.Ordinal));
        }

        var log = new List<string>();
        using TestSceneEnvironment scene = NewScene(log);
        using var deck = Presentation.Load(stream.ToArray());
        using var session = RenderSession.Create(deck, null, scene.Fonts, scene.Builder);

        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        Assert.AreEqual("before, choice, after", string.Join(", ", log.TakeLast(3)));
        CollectionAssert.DoesNotContain(log, "fallback");

        static string Format(int id, string name)
        {
            return Shape.Replace("{0}", id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("{1}", name, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void Walk_SeventyNestedGroups_AreCutAt64()
    {
        var log = new List<string>();
        using TestSceneEnvironment scene = NewScene(log);
        ShapeCollection top = scene.AddSlide().Shapes.Shapes;
        ShapeCollection shapes = top;
        for (int depth = 1; depth <= 70; depth++)
        {
            shapes = AddGroup(shapes).Shapes;
            _ = TestSceneEnvironment.AddBox(shapes, FormattableString.Invariant($"{depth}"));
        }

        _ = TestSceneEnvironment.AddBox(top, "last");

        ScenePage page = scene.BuildSlide(0);

        CollectionAssert.AreEqual(Enumerable.Range(1, 64).Select(depth => FormattableString.Invariant($"{depth}")).Append("last").ToArray(), log);
        Assert.AreEqual(129, Count(page, Opcode.BeginElement));
        scene.Sink.AssertCodes("PS2409");
    }

    [TestMethod]
    public void Walk_MoreShapesThanTheLimit_DrawsTheFirst()
    {
        var log = new List<string>();
        using TestSceneEnvironment scene = NewScene(log);
        ShapeCollection shapes = scene.AddSlide().Shapes.Shapes;
        for (int i = 0; i < 12; i++)
        {
            _ = TestSceneEnvironment.AddBox(shapes, FormattableString.Invariant($"{i}"));
        }

        _ = scene.BuildSlide(0, new RenderOptions { Limits = new SceneLimits(MaxShapesPerPage: 10) });

        Assert.AreEqual("0,1,2,3,4,5,6,7,8,9", string.Join(',', log));
        scene.Sink.AssertCodes("PS2409");
        scene.Sink.Clear();
        log.Clear();
        _ = scene.BuildSlide(0, new RenderOptions { Limits = new SceneLimits(MaxShapesPerPage: 12) });
        Assert.HasCount(12, log);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void Walk_EveryCommandLimit_LeavesABalancedPage()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes) };
        ShapeCollection shapes = scene.AddSlide().Shapes.Shapes;
        for (int i = 0; i < 4; i++)
        {
            GroupShape group = AddGroup(shapes);
            group.Format.Effects = s_shadow;
            _ = TestSceneEnvironment.AddBox(group.Shapes, "a");
            _ = TestSceneEnvironment.AddBox(group.Shapes, "b");
        }

        // A group has 4 commands of its own and each box 5.
        const int All = 4 * (4 + 5 + 5);
        for (int limit = 1; limit <= All; limit++)
        {
            scene.Sink.Clear();
            ScenePage page = scene.BuildSlide(0, new RenderOptions { Limits = new SceneLimits(MaxCommandsPerPage: limit) });

            Command[] commands = page.DisplayList.Commands.ToArray();
            Assert.IsLessThanOrEqualTo(limit, commands.Length);
            Assert.AreEqual(Count(page, Opcode.BeginElement), Count(page, Opcode.EndElement));
            Assert.AreEqual(Count(page, Opcode.PushTransform), Count(page, Opcode.PopTransform));
            scene.Sink.AssertCount("PS2409", limit == All ? 0 : 1);
            Assert.AreEqual(limit == All ? 0 : 1, scene.Sink.Count, FormattableString.Invariant($"limit {limit}"));
        }

        Assert.AreEqual(All, scene.BuildSlide(0).DisplayList.Commands.Length);
    }

    [TestMethod]
    public void Walk_Group_IsALayerOnlyWhenItHasTo()
    {
        using var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes) };
        GroupShape group = AddGroup(scene.AddSlide().Shapes.Shapes);
        _ = TestSceneEnvironment.AddBox(group.Shapes, "a");
        Assert.AreEqual(0, Layers(OutputColorMode.Color));

        group.BlackWhiteMode = BlackWhiteMode.Black;
        Assert.AreEqual(0, Layers(OutputColorMode.Color));
        Assert.AreEqual(1, Layers(OutputColorMode.Grayscale));
        group.BlackWhiteMode = BlackWhiteMode.Automatic;
        Assert.AreEqual(0, Layers(OutputColorMode.Grayscale));

        group.Format.Effects = s_shadow;
        Assert.AreEqual(1, Layers(OutputColorMode.Color));
        group.Format.Effects = EffectList.Empty;
        Assert.AreEqual(0, Layers(OutputColorMode.Color));

        int Layers(OutputColorMode mode)
        {
            return Count(scene.BuildSlide(0, new RenderOptions { ColorMode = mode }), Opcode.PushLayer);
        }
    }

    [TestMethod]
    public void SceneLimits_Defaults_AndNegativeValues()
    {
        Assert.AreEqual(new SceneLimits(64, 100_000, 1_000_000, 1), SceneLimits.Default);
        Assert.AreSame(SceneLimits.Default, new RenderOptions().Limits);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SceneLimits(MaxGroupDepth: -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SceneLimits.Default with { MaxCommandsPerPage = -1 });
    }

    private static readonly EffectList s_shadow = new(OuterShadow: new OuterShadow(
        ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(4), Length.FromPoints(3), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.Bottom, true));

    private static TestSceneEnvironment NewScene(List<string> log)
    {
        return new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes with { Fill = new TestPart(element => log.Add(element.Shape.Name)) }) };
    }

    private static GroupShape AddGroup(ShapeCollection shapes)
    {
        var group = new GroupShape();
        shapes.Add(group);
        return group;
    }

    private static int Count(ScenePage page, Opcode opcode)
    {
        return page.DisplayList.Commands.ToArray().Count(command => command.Opcode == opcode);
    }
}
