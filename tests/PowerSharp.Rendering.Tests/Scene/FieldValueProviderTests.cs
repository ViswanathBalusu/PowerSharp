// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>Slide number and date fields on rendered pages (T07.22.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FieldValueProviderTests
{
    [TestMethod]
    [Requirement("RR-DOM-005")]
    [DataRow(FieldRendering.Evaluated, "3|1/15/2024")]
    [DataRow(FieldRendering.Cached, "old number|old date")]
    public void SlideNumberAndDate_FollowTheOption(FieldRendering fields, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        scene.Presentation.FirstSlideNumber = 2;
        AutoShape shape = scene.Presentation.Slides[1].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.RemoveItemAt(0);
        var format = new RunProperties { Language = "en-US", Size = Length.FromPoints(20), Latin = new TextFont(TestFonts.DefaultRegularFamily) };
        paragraph.AppendField(FieldType.SlideNumber, format).CachedText = "old number";
        _ = paragraph.AppendRun("|", format);
        paragraph.AppendField(FieldType.DateTimeFormat(1), format).CachedText = "old date";

        ScenePage page = scene.BuildSlide(1, new RenderOptions { Time = scene.Clock, Fields = fields });

        Assert.AreEqual(expected, Text(page));
    }

    private static string Text(ScenePage page)
    {
        return string.Concat(page.Commands(Opcode.DrawGlyphRun)
            .Select(command => command.AsDrawGlyphRun(page.DisplayList.Payloads))
            .Select(view => ((GlyphRun)page.DisplayList.Resources.GlyphRuns[view.GlyphRun]).SourceText));
    }
}
