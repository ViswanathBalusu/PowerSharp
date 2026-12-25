// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Navigation;

/// <summary>The hyperlinks of shapes in whole exports (FR-SVG-080 to FR-SVG-082).</summary>
[TestClass]
public sealed class SvgLinkExportTests
{
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";

    [TestMethod]
    [Requirement("FR-SVG-082")]
    public void InADeck_JumpsNameTheFilesOfTheirPages()
    {
        using Presentation presentation = Deck();
        var output = new MemoryExportOutput();

        SvgDeckExportResult result = presentation.SaveAsSvg(output);

        string[] first = Targets(Text(output, result.Files[0]));
        Assert.AreEqual(result.Files[1] + " https://example.com/a%20b", string.Join(' ', first));
        Assert.IsEmpty(Targets(Text(output, result.Files[1])));
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    [Requirement("FR-SVG-082")]
    public void InASingleSlide_AUriStays_AndAJumpIsDropped()
    {
        using Presentation presentation = Deck();
        using var output = new MemoryStream();

        SvgExportResult result = presentation.Slides[0].SaveAsSvg(output);

        Assert.AreEqual("https://example.com/a%20b", string.Join(' ', Targets(Encoding.UTF8.GetString(output.ToArray()))));
        Assert.Contains("PS2908", result.Summary.Diagnostics.Select(static d => d.Code.ToString()));
    }

    // Two slides; the first has a rectangle that jumps to the next slide and one that opens an address.
    private static Presentation Deck()
    {
        Presentation presentation = ExportDecks.Shapes(2);
        Shape jump = presentation.Slides[0].Shapes.Shapes[0];
        jump.ClickAction = Hyperlink.NextSlide;
        Shape address = presentation.Slides[0].Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, ExportDecks.Box(200, 200, 40, 40));
        address.ClickAction = Hyperlink.ToUrl("https://example.com/a b");
        return presentation;
    }

    private static string Text(MemoryExportOutput output, string name)
    {
        return Encoding.UTF8.GetString(output.Files[name].Span);
    }

    private static string[] Targets(string svg)
    {
        return [.. XDocument.Parse(svg).Descendants(s_svg + "a").Select(a => (a.Attribute(s_xlink + "href") ?? a.Attribute("href"))!.Value)];
    }
}
