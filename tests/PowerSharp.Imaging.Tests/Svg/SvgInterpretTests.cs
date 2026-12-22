// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>The interpretation of an SVG document into a vector image in points (RR-IMG-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgInterpretTests
{
    [TestMethod]
    [Requirement("RR-IMG-001")]
    [DataRow("width=\"80\" height=\"40\"", 60f, 30f)]
    [DataRow("width=\"2in\" height=\"1in\"", 144f, 72f)]
    [DataRow("viewBox=\"0 0 200 100\"", 150f, 75f)]
    [DataRow("", 225f, 112.5f)]
    [DataRow("width=\"1000000\" height=\"500000\"", 100_000f, 50_000f)]
    public void Interpret_HasTheNaturalSizeInPoints(string attributes, float width, float height)
    {
        SvgDocument document = Load(attributes, "<rect width=\"10\" height=\"10\"/>");

        VectorImage image = document.Interpret(new SvgInterpretOptions());

        Assert.AreEqual(new SizeF(width, height), image.Size);
        Assert.AreEqual(image.Size, document.IntrinsicSize);
        Assert.AreEqual(new RectangleF(0, 0, width, height), image.Bounds);
        Assert.AreEqual(image.Size, image.Content.PageSize);
    }

    [TestMethod]
    [Requirement("RR-IMG-001")]
    public void Interpret_UsesPaintServers()
    {
        SvgDocument document = Load(
            "width=\"80\" height=\"40\"",
            "<linearGradient id=\"g\"><stop stop-color=\"#F00\"/><stop offset=\"1\" stop-color=\"#00F\"/></linearGradient><rect width=\"80\" height=\"40\" fill=\"url(#g)\"/>");

        string text = DisplayListTextWriter.ToText(document.Interpret(new SvgInterpretOptions()).Content);

        Assert.Contains("LinearGradient", text);
        Assert.Contains("FillPath", text);
    }

    private static SvgDocument Load(string attributes, string body)
    {
        return SvgDocument.Load(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" " + attributes + ">" + body + "</svg>"), new SvgLoadOptions());
    }
}