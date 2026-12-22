// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>The single-slide entry points (T29.02.03, IR-SVG-001, IR-SVG-006, FR-SVG-002, FR-SVG-005).</summary>
[TestClass]
public sealed class SvgExportTests
{
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";

    [TestMethod]
    public void SaveAsSvg_WritesAWellFormedDocumentOfTheSlide()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        long version = presentation.Version;
        using var output = new MemoryStream();

        SvgExportResult result = presentation.Slides[1].SaveAsSvg(output);

        byte[] bytes = output.ToArray();
        Assert.IsTrue(Encoding.UTF8.GetString(bytes).StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", StringComparison.Ordinal));
        XElement root = XDocument.Load(new MemoryStream(bytes)).Root!;
        Assert.AreEqual(s_svg + "svg", root.Name);
        // The default slide is 960 x 540 points, and a pixel is 1/96 inch.
        Assert.AreEqual("0 0 960 540", root.Attribute("viewBox")!.Value);
        Assert.AreEqual("1280px", root.Attribute("width")!.Value);
        Assert.AreEqual("720px", root.Attribute("height")!.Value);
        uint id = presentation.Slides[1].Id;
        Assert.AreEqual(2, root.Descendants(s_svg + "g").Count(g => g.Attribute("id")?.Value.StartsWith($"s{id}-", StringComparison.Ordinal) == true));
        Assert.AreEqual((1, (long)bytes.Length, "svg"), (result.Summary.PageCount, result.Summary.BytesWritten, result.Summary.Format));
        Assert.AreEqual(root.DescendantsAndSelf().Count(), result.Statistics.Elements);
        Assert.AreEqual(version, presentation.Version);
    }

    /// <summary>An EMF of a slide is drawn with paths, or as an image.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SaveAsSvg_MetafileOfASlide_IsVectorsOrPixels(bool asImages)
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        ImageReference picture = presentation.Images.Add(TestMetafile.Create()).Reference;
        _ = presentation.Slides[0].Shapes.Shapes.AddPicture(picture, ExportDecks.Box(20, 30, 100, 50), PictureFit.Stretch);
        using var output = new MemoryStream();

        _ = presentation.Slides[0].SaveAsSvg(output, new SvgExportOptions { MetafilesAsImages = asImages });

        XElement root = XDocument.Load(new MemoryStream(output.ToArray())).Root!;
        Assert.AreEqual(asImages ? 1 : 0, root.Descendants(s_svg + "image").Count());
        Assert.AreEqual(!asImages, root.ToString().Contains("#00FF00", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Two runs that look the same are one word of the layout; each has a span and a call of its own.</summary>
    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void SaveAsSvg_CallsBackForEveryRun()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        AutoShape shape = presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ExportDecks.Box(100, 100, 300, 100), "One");
        _ = shape.TextBody!.Paragraphs[0].AppendRun(" two");
        _ = shape.TextBody.AddParagraph().AppendRun("three");
        var seen = new List<string>();
        var options = new SvgExportOptions
        {
            Callbacks = new SvgCallbacks(OnTextSpan: span =>
            {
                seen.Add(((Run)span.Run).Text);
                span.SetData("index", seen.Count.ToString(CultureInfo.InvariantCulture));
            }),
        };

        var root = XElement.Parse(presentation.Slides[0].ToSvgString(options));

        Assert.AreEqual("One| two|three", string.Join('|', seen));
        Assert.AreEqual("1|2|3", string.Join('|', root.Descendants(s_svg + "tspan").Select(static span => span.Attribute("data-index")?.Value).OfType<string>()));
    }

    [TestMethod]
    public void ToSvgString_OmitsTheDeclaration()
    {
        using Presentation presentation = ExportDecks.Shapes(1);

        string svg = presentation.Slides[0].ToSvgString();

        Assert.IsTrue(svg.StartsWith("<svg", StringComparison.Ordinal));
        Assert.AreEqual(s_svg + "svg", XElement.Parse(svg).Name);
    }

    [TestMethod]
    public void SaveAsSvg_HiddenSlide_IsWritten()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        presentation.Slides[0].Hidden = true;

        Assert.IsNotNull(XElement.Parse(presentation.Slides[0].ToSvgString()));
    }

    [TestMethod]
    public void SaveAsSvg_CallbackThatMutatesTheDeck_FailsWithPs2901AndWritesNothing()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        var options = new SvgExportOptions { Callbacks = new SvgCallbacks(context => context.Shape.Name = "changed") };
        using var output = new MemoryStream();

        SvgExportException error = Assert.ThrowsExactly<SvgExportException>(() => presentation.Slides[0].SaveAsSvg(output, options));

        Assert.AreEqual("PS2901", error.Code.ToString());
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [Requirement("FR-SVG-060")]
    public void SaveAsSvg_Text_IsATextElementWithItsCharacters()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(ExportDecks.Box(10, 10, 200, 40), "Hello");

        var svg = XElement.Parse(presentation.Slides[0].ToSvgString(new SvgExportOptions { Fonts = SvgFontMode.SystemOnly }));

        Assert.AreEqual("Hello", string.Concat(svg.Descendants(svg.Name.Namespace + "text").Select(static e => e.Value)));
    }

    [TestMethod]
    public void SaveAsSvg_Cancelled_WritesNothing()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => presentation.Slides[0].SaveAsSvg(output, null, new CancellationToken(canceled: true)));

        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void PageExporter_WritesTheSlideOfItsPosition()
    {
        using Presentation presentation = ExportDecks.Shapes(2);
        var exporter = new SvgPageExporter(slidePosition: 2);
        using var direct = new MemoryStream();
        using var through = new MemoryStream();

        _ = presentation.Slides[1].SaveAsSvg(direct);
        exporter.Export(presentation, through);

        Assert.AreEqual("svg", exporter.Format);
        CollectionAssert.AreEqual(direct.ToArray(), through.ToArray());
    }
}
