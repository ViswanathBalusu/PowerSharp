// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>The order in which the elements of a page are read (T24.15.06, FR-SCN-408).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-408")]
public sealed class ReadingOrderTests
{
    /// <summary>The shapes were drawn as d, title, b, c, a; they stand as title / a b / c d, and b is a little lower than a.</summary>
    [TestMethod]
    [DataRow(ReadingOrderMode.Document, false, "d title b c a")]
    [DataRow(ReadingOrderMode.TitleFirst, false, "title d b c a")]
    [DataRow(ReadingOrderMode.Visual, false, "title a b c d")]
    [DataRow(ReadingOrderMode.Visual, true, "title b a d c")]
    public void Elements_AreReadInTheOrderOfTheOptions(ReadingOrderMode mode, bool rightToLeft, string expected)
    {
        using TestSceneEnvironment scene = NewScene();
        scene.Presentation.Settings.RightToLeft = rightToLeft;
        Add(scene, "d", 300, 300);
        Add(scene, "title", 100, 20).Placeholder = new Placeholder(PlaceholderType.Title);
        Add(scene, "b", 300, 120);
        Add(scene, "c", 100, 300);
        Add(scene, "a", 100, 100);

        Assert.AreEqual(expected, Read(scene, mode));
    }

    /// <summary>The paragraphs and lists of a text stay together, and shapes in a group are ordered as the others.</summary>
    [TestMethod]
    public void ParagraphsAndGroups_KeepTheirPlace()
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape low = Add(scene, "low", 100, 300);
        AutoShape high = Add(scene, "one", 100, 20);
        foreach (string text in (string[])["two", "three"])
        {
            Write(high.TextBody!.AddParagraph(), text);
        }

        high.TextBody!.Paragraphs[1].Properties.Bullet = new Bullet.Character("-");
        _ = scene.Presentation.Slides[0].Shapes.Group([low, Add(scene, "middle", 100, 160)]);

        Assert.AreEqual("one - two three middle low", Read(scene, ReadingOrderMode.Visual));
    }

    [TestMethod]
    public void TheOrder_ChangesNothingThatIsDrawn()
    {
        using TestSceneEnvironment scene = NewScene();
        Add(scene, "b", 100, 300);
        Add(scene, "a", 100, 20);

        Opcode[] Commands(ReadingOrderMode mode)
        {
            return [.. scene.BuildSlide(0, Options(mode)).DisplayList.Commands.ToArray().Select(static command => command.Opcode)];
        }

        CollectionAssert.AreEqual(Commands(ReadingOrderMode.Document), Commands(ReadingOrderMode.Visual));
    }

    /// <summary>Bent text is drawn as outlines; its element says what they show.</summary>
    [TestMethod]
    [Requirement("FR-SCN-406")]
    public void BentText_HasItsActualText()
    {
        using TestSceneEnvironment scene = NewScene();
        Add(scene, "Bent", 100, 20).TextBody!.Properties.Warp = new TextWarp(TextWarpPreset.Wave1);

        StructureTag tag = Tags(scene.BuildSlide(0, Options(ReadingOrderMode.Visual)))[0];

        Assert.AreEqual((StructureRole.P, "Bent", 0), (tag.Role, tag.ActualText, tag.ReadingOrder));
    }

    private static RenderOptions Options(ReadingOrderMode mode)
    {
        return new RenderOptions { Structure = StructureMode.Tagged, ReadingOrder = mode };
    }

    private static TestSceneEnvironment NewScene()
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
    }

    private static AutoShape Add(TestSceneEnvironment scene, string text, double x, double y)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(x, y, 150, 100), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        Write(shape.TextBody.Paragraphs[0], text);
        return shape;
    }

    private static void Write(Paragraph paragraph, string text)
    {
        _ = paragraph.AppendRun(text, new RunProperties { Language = "en-US", Latin = new TextFont(TestFonts.DefaultRegularFamily) });
    }

    private static List<StructureTag> Tags(ScenePage page)
    {
        var tags = new List<StructureTag>();
        int depth = 0;
        foreach (Command command in page.DisplayList.Commands.ToArray())
        {
            depth += command.Opcode switch { Opcode.BeginTag => 1, Opcode.EndTag => -1, _ => 0 };
            if (command.Opcode == Opcode.BeginTag && depth == 2)
            {
                tags.Add((StructureTag)page.DisplayList.Resources[command.AsBeginTag().Tag]);
            }
        }

        return tags;
    }

    /// <summary>Gets the texts of the elements below the page in the order in which exports write them.</summary>
    private static string Read(TestSceneEnvironment scene, ReadingOrderMode mode)
    {
        ScenePage page = scene.BuildSlide(0, Options(mode));
        var texts = new List<string>();
        foreach (string line in StructureDump.Of(page.DisplayList, text: true).Split('\n'))
        {
            string[] runs = [.. line.Split('[').Skip(1).Select(static run => run.Split(']')[0])];
            if (line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ' && !line.Contains("Artifact", StringComparison.Ordinal))
            {
                texts.Add(string.Join(' ', runs));
            }
            else if (runs.Length > 0)
            {
                texts[^1] = (texts[^1] + " " + string.Join(' ', runs)).Trim();
            }
        }

        ImmutableArray<int> order = StructureTag.OrderSiblings([.. Tags(page)]);
        return string.Join(' ', order.Select(index => texts[index]));
    }
}
