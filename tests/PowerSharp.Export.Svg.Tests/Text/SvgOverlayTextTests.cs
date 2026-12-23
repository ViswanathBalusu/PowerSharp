// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>T29.09.03: the invisible text over content that draws the characters in another way.</summary>
[TestClass]
public sealed class SvgOverlayTextTests
{
    [TestMethod]
    [Requirement("FR-SVG-068")]
    public void AnOutlinedRun_HasItsTextWithItsWidth()
    {
        XElement text = Texts(SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "BB", [2, 2])], mode: SvgTextMode.Outlines, accessibility: true)).Single();

        Assert.AreEqual("BB", text.Value);
        Assert.AreEqual("20", (string?)text.Attribute("textLength"));
        Assert.AreEqual("spacingAndGlyphs", (string?)text.Attribute("lengthAdjust"));
    }

    [TestMethod]
    [Requirement("FR-SVG-070")]
    [DataRow(SvgTextMode.Text)]
    [DataRow(SvgTextMode.Outlines)]
    public void TheRunOverColorGlyphs_WhichHasNoPaint_HasItsText(SvgTextMode mode)
    {
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "BB", [2, 2])],
            mode: mode,
            accessibility: true,
            draw: static (DisplayListBuilder builder, GlyphRunId run, PaintId paint) => builder.DrawGlyphRun(run));

        XElement text = Texts(svg).Single();
        Assert.AreEqual("BB", text.Value);
        Assert.AreEqual("0", (string?)text.Attribute("fill-opacity"));
        Assert.DoesNotContain("<path", svg);
        Assert.DoesNotContain("<use", svg);
    }

    [TestMethod]
    public void WithoutAccessibility_TheRunWithoutPaintWritesNothing()
    {
        // The painted run is the one text element.
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "BB", [2, 2])],
            draw: static (DisplayListBuilder builder, GlyphRunId run, PaintId paint) =>
            {
                builder.DrawGlyphRun(run);
                builder.DrawGlyphRun(run, paint);
            });

        Assert.HasCount(1, Texts(svg));
    }

    private static XElement[] Texts(string svg)
    {
        return [.. XElement.Parse("<svg xmlns:xlink=\"http://www.w3.org/1999/xlink\">" + svg + "</svg>").Descendants("text")];
    }
}
