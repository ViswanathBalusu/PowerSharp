// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of <see cref="ShapeCollection.AddTextBox"/> (T09.08.02, FR-SHP-251, FR-SHP-258): the defaults of a text box, which are those of spec 09 section 6.16 and of PowerPoint 2019 (16.0 build 20625), and the paragraphs of
/// its initial text, split as spec 11 section 6.6.1 says.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-251")]
[Requirement("FR-SHP-258")]
public sealed class AddTextBoxTests
{
    private static AutoShape Add(ShapeDeck deck, string? text = null)
    {
        return deck.Slide.Shapes.Shapes.AddTextBox(Box(100, 200, 3_000, 400), text);
    }

    private static string Describe(TextBody body)
    {
        return string.Join('|', body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.Select(static item => item switch
        {
            Run run => "[" + run.Text + "]",
            LineBreak => "<br>",
            _ => "?",
        }))));
    }

    [TestMethod]
    public void WithoutText_ItIsAnEmptyTextBoxWithTheDefaults()
    {
        var deck = new ShapeDeck();
        long version = deck.Presentation.Version;

        AutoShape box = Add(deck);

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(ShapeKind.TextBox, box.Kind);
        Assert.IsTrue(box.IsTextBox);
        Assert.AreEqual("TextBox 1", box.Name);
        Assert.AreEqual(PresetShape.Rectangle, ((PresetGeometry)box.Geometry!).Preset);
        Assert.AreEqual(At(100, 200), box.Transform!.Offset);
        Assert.AreEqual(Sized(3_000, 400), box.Transform.Extent);
        Assert.AreEqual(Fill.None, box.Format.Fill);
        Assert.IsNull(box.Format.Line);
        Assert.IsFalse(box.HasPreserved, "A text box has no style, so nothing draws a line or a fill.");
        TextBodyProperties properties = box.TextBody!.Properties;
        Assert.AreEqual(TextWrapping.Square, properties.Wrap);
        Assert.IsInstanceOfType<Autofit.Shape>(properties.Autofit);
        Assert.IsNull(properties.Anchor);
        Assert.AreEqual(string.Empty, Describe(box.TextBody));
        Assert.IsNull(box.TextBody.Paragraphs[0].Properties.Alignment);
    }

    [TestMethod]
    [DataRow("one", "[one]")]
    [DataRow("", "")]
    [DataRow("one\ntwo", "[one]|[two]")]
    [DataRow("one\r\ntwo\rthree\u2029four", "[one]|[two]|[three]|[four]")]
    [DataRow("\n", "|")]
    [DataRow("\r\n\r\n", "||")]
    [DataRow("\n\r", "||")]
    [DataRow("end\n", "[end]|")]
    [DataRow("\nstart", "|[start]")]
    [DataRow("a\vb\u2028c", "[a]<br>[b]<br>[c]")]
    [DataRow("a\v\nb", "[a]<br>|[b]")]
    [DataRow(" tab\tand space ", "[ tab\tand space ]")]
    public void Text_IsSplitIntoParagraphsAndLineBreaks(string text, string expected)
    {
        var deck = new ShapeDeck();
        long version = deck.Presentation.Version;

        AutoShape box = Add(deck, text);

        Assert.AreEqual(expected, Describe(box.TextBody!));
        Assert.AreEqual(version + 1, deck.Presentation.Version);
    }

    [TestMethod]
    public void ItIsWrittenAsPowerPointWritesATextBox()
    {
        var deck = new ShapeDeck();
        _ = Add(deck, "Hello\nworld");

        XElement written = NewShapeXml.WriteShapes(deck.Slide.Shapes).Single();

        Assert.AreEqual("1", NewShapeXml.Child(NewShapeXml.Child(written, "nvSpPr"), "cNvSpPr").Attribute("txBox")?.Value);
        Assert.IsNull(written.Element(XName.Get("style", NewShapeXml.P)));
        NewShapeXml.AssertContent(
            "<a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/>",
            NewShapeXml.Child(written, "spPr"),
            "p:spPr");
        NewShapeXml.AssertContent(
            "<a:bodyPr wrap=\"square\" rtlCol=\"0\"><a:spAutoFit/></a:bodyPr><a:lstStyle/><a:p><a:r><a:t>Hello</a:t></a:r></a:p><a:p><a:r><a:t>world</a:t></a:r></a:p>",
            NewShapeXml.Child(written, "txBody"),
            "p:txBody");
    }

    [TestMethod]
    public void AnInvalidArgument_ChangesNothing()
    {
        var deck = new ShapeDeck();
        long version = deck.Presentation.Version;

        Assert.AreEqual("text", Assert.ThrowsExactly<ArgumentException>(() => Add(deck, "a\nb\ud800")).ParamName);
        Assert.AreEqual("bounds", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Slide.Shapes.Shapes.AddTextBox(Box(0, 0, -1, 0))).ParamName);

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(2u, Add(deck).Id, "No ID was used.");
    }
}
