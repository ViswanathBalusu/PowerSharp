// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>The icons of OLE objects with their labels (T15.08.04). The font is made in the test.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-093")]
[Requirement("FR-MED-094")]
public sealed class OleIconRendererTests
{
    private static readonly Size2D s_size = new(Length.FromPoints(90), Length.FromPoints(60));

    [TestMethod]
    public void Draw_Label_IsInTheMiddleBelowThePage()
    {
        XElement[] parts = [.. XElement.Parse(OleIconRenderer.Draw("a very long name of a file.docx", 60, 60)).Elements()];

        Assert.AreEqual("path path text text", string.Join(' ', parts.Select(static part => part.Name.LocalName)));
        Assert.AreEqual("a very lon|\u2026file.docx", string.Join('|', parts[2..].Select(static part => part.Value)));

        // Two lines of 10 points, each 12 high, end at the lower edge; the page has 90 % of the other 36 points.
        Assert.AreEqual("30 45.5 10|30 57.5 10", string.Join('|', parts[2..].Select(static part => $"{(string?)part.Attribute("x")} {(string?)part.Attribute("y")} {(string?)part.Attribute("font-size")}")));
        Assert.AreEqual("M17.85 1.8H34.86L42.15 9.09V34.2H17.85Z", (string?)parts[0].Attribute("d"));
    }

    [TestMethod]
    public void RenderIcon_HasTheProportionsOfTheFrame_AndTheSameBytesAgain()
    {
        using var deck = new FitTestDeck();
        var renderer = new OleIconRenderer(deck.Fonts);
        var request = new OleIconRequest("notes.txt", "Package", s_size);

        Assert.AreEqual((240, 160), SizeOf(renderer.RenderIcon(request)));
        Assert.AreEqual((203, 128), SizeOf(renderer.RenderIcon(request with { Size = null })));
        CollectionAssert.AreEqual(renderer.RenderIcon(request).ToArray(), renderer.RenderIcon(request).ToArray());
    }

    // The label comes from a file name, which can hold anything.
    [TestMethod]
    [DataRow("a.txt", "a.txt")]
    [DataRow("", "")]
    [DataRow("a\u0001b\r\ncd\uFFFFe", "abcde")]
    [DataRow("0123456789abc", "0123456789|abc")]
    [DataRow("a very long name of a file.docx", "a very lon|\u2026file.docx")]
    [DataRow("</text><script>", "</text><sc|ript>")]
    public void Break_Label_IsAtMostTwoLinesOfText(string label, string expected)
    {
        Assert.AreEqual(expected, string.Join('|', OleIconRenderer.Break(label, 10)));
    }

    [TestMethod]
    public void Break_HalfOfASurrogatePair_IsLeftOut()
    {
        Assert.AreEqual("ab", Assert.ContainsSingle(OleIconRenderer.Break("a" + (char)0xD800 + "b", 10)));
    }

    [TestMethod]
    public void RenderIcon_HostileRequests_ArePictures()
    {
        using var deck = new FitTestDeck();
        var renderer = new OleIconRenderer(deck.Fonts);
        foreach (OleIconRequest request in new[]
        {
            new OleIconRequest("</text><image href=\"file:///etc/passwd\"/>&", null, s_size),
            new OleIconRequest(new string('x', 100_000), null, new Size2D(Length.FromPoints(1), Length.FromPoints(4000))),
            new OleIconRequest("a", null, new Size2D(Length.FromPoints(50_000), Length.FromPoints(1))),
        })
        {
            (int width, int height) = SizeOf(renderer.RenderIcon(request));
            Assert.IsLessThanOrEqualTo(2048, Math.Max(width, height));
        }
    }

    [TestMethod]
    public void AddOleObject_WithTheRenderer_HasTheFileNameInItsPreview()
    {
        using var deck = new FitTestDeck();
        deck.Presentation.OleIconRenderer = new OleIconRenderer(deck.Fonts);
        Rect2D bounds = new(Length.FromPoints(10), Length.FromPoints(10), s_size.Width, s_size.Height);

        OleObjectFrame frame = deck.Slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1, 2, 3 }, "notes.txt"), bounds);

        using Stream preview = deck.Presentation.Blobs.Get(frame.Preview!.Blip.Image!.Value.Id).OpenRead();
        using var bytes = new MemoryStream();
        preview.CopyTo(bytes);
        CollectionAssert.AreEqual(new OleIconRenderer(deck.Fonts).RenderIcon(new OleIconRequest("notes.txt", "Package", s_size)).ToArray(), bytes.ToArray());
    }

    private static (int Width, int Height) SizeOf(ReadOnlyMemory<byte> png)
    {
        using var image = RasterImage.Decode(png.Span);
        return (image.Width, image.Height);
    }
}
