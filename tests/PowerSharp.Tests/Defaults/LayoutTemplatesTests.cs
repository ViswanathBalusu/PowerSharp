// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using System.Xml.Linq;
using PowerSharp.Defaults;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Defaults;

/// <summary>Tests of the placeholder templates of the layout types (T07.12.03). The expected placeholders are written from the meaning of the <c>ST_SlideLayoutType</c> tokens.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-043")]
public sealed class LayoutTemplatesTests
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    // The content placeholders: the type of p:ph, with the schema default obj. Vertical ones end in "|".
    private static readonly (SlideLayoutType Type, string Token, string Placeholders)[] s_expected =
    [
        (SlideLayoutType.Title, "title", "ctrTitle subTitle"),
        (SlideLayoutType.Text, "tx", "title body"),
        (SlideLayoutType.TwoColumnText, "twoColTx", "title body body"),
        (SlideLayoutType.Table, "tbl", "title tbl"),
        (SlideLayoutType.TextAndChart, "txAndChart", "title body chart"),
        (SlideLayoutType.ChartAndText, "chartAndTx", "title chart body"),
        (SlideLayoutType.Diagram, "dgm", "title dgm"),
        (SlideLayoutType.Chart, "chart", "title chart"),
        (SlideLayoutType.TextAndClipArt, "txAndClipArt", "title body clipArt"),
        (SlideLayoutType.ClipArtAndText, "clipArtAndTx", "title clipArt body"),
        (SlideLayoutType.TitleOnly, "titleOnly", "title"),
        (SlideLayoutType.Blank, "blank", ""),
        (SlideLayoutType.TextAndObject, "txAndObj", "title body obj"),
        (SlideLayoutType.ObjectAndText, "objAndTx", "title obj body"),
        (SlideLayoutType.ObjectOnly, "objOnly", "obj"),
        (SlideLayoutType.SingleObject, "obj", "title obj"),
        (SlideLayoutType.TextAndMedia, "txAndMedia", "title body media"),
        (SlideLayoutType.MediaAndText, "mediaAndTx", "title media body"),
        (SlideLayoutType.ObjectOverText, "objOverTx", "title obj body"),
        (SlideLayoutType.TextOverObject, "txOverObj", "title body obj"),
        (SlideLayoutType.TextAndTwoObjects, "txAndTwoObj", "title body obj obj"),
        (SlideLayoutType.TwoObjectsAndText, "twoObjAndTx", "title obj obj body"),
        (SlideLayoutType.TwoObjectsOverText, "twoObjOverTx", "title obj obj body"),
        (SlideLayoutType.FourObjects, "fourObj", "title obj obj obj obj"),
        (SlideLayoutType.VerticalText, "vertTx", "title body|"),
        (SlideLayoutType.ClipArtAndVerticalText, "clipArtAndVertTx", "title clipArt body|"),
        (SlideLayoutType.VerticalTitleAndText, "vertTitleAndTx", "title| body|"),
        (SlideLayoutType.VerticalTitleAndTextOverChart, "vertTitleAndTxOverChart", "title| body| chart"),
        (SlideLayoutType.TwoObjects, "twoObj", "title obj obj"),
        (SlideLayoutType.ObjectAndTwoObjects, "objAndTwoObj", "title obj obj obj"),
        (SlideLayoutType.TwoObjectsAndObject, "twoObjAndObj", "title obj obj obj"),
        (SlideLayoutType.Custom, "cust", "title"),
        (SlideLayoutType.SectionHeader, "secHead", "title body"),
        (SlideLayoutType.TwoTextAndTwoObjects, "twoTxTwoObj", "title body obj body obj"),
        (SlideLayoutType.ObjectWithCaption, "objTx", "title obj body"),
        (SlideLayoutType.PictureWithCaption, "picTx", "title pic body"),
    ];

    [TestMethod]
    public void EveryTypeHasOneTemplate()
    {
        Assert.HasCount(36, s_expected);
        CollectionAssert.AreEquivalent(Enum.GetValues<SlideLayoutType>().Where(static t => t != SlideLayoutType.Unknown).ToArray(), LayoutTemplates.Types.ToArray());
    }

    [TestMethod]
    public void EveryTemplate_HasThePlaceholdersOfItsType_OnTheSlideAndWithoutOverlap()
    {
        foreach ((SlideLayoutType type, string token, string placeholders) in s_expected)
        {
            XElement layout = Load(type);
            Assert.AreEqual(token, layout.Attribute("type")!.Value);
            XElement[] markers = [.. layout.Descendants(s_p + "ph")];
            string content = string.Join(' ', markers.Select(Describe).Where(static d => d is not ("dt" or "ftr" or "sldNum")));
            Assert.AreEqual(placeholders, content, token);
            Assert.AreEqual("dt ftr sldNum", string.Join(' ', markers.Select(Describe).TakeLast(3)), token);
            Assert.HasCount(markers.Length, markers.Select(static m => (string?)m.Attribute("idx") ?? "0").Distinct().ToArray(), token);
            AssertFrames(layout, token);
        }
    }

    [TestMethod]
    public void ApplyTo_FillsALayoutWithPlaceholdersThatTheMasterBinds()
    {
        using var presentation = Presentation.Create();
        foreach ((SlideLayoutType type, _, string placeholders) in s_expected)
        {
            var layout = new SlideLayout(presentation);
            LayoutTemplates.ApplyTo(layout, type);
            int content = placeholders.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.HasCount(content + 3, layout.Shapes.Shapes.ToArray(), type.ToString());
            Assert.IsTrue(layout.Shapes.Shapes.All(static s => s.Placeholder is not null), type.ToString());
        }
    }

    [TestMethod]
    public void ApplyTo_ReplacesThePrompts()
    {
        using var presentation = Presentation.Create();
        var layout = new SlideLayout(presentation);
        LayoutTemplates.ApplyTo(layout, SlideLayoutType.Text, new PlaceholderPromptTexts { Title = "Titel", Text = "Inhalt" });
        string[] texts = [.. layout.Shapes.Shapes.Take(2).Select(static s => ((ITextBodyOwner)s).TextBody!.Paragraphs[0].Runs.First().Text)];
        Assert.AreEqual("Titel Inhalt", string.Join(' ', texts));
    }

    [TestMethod]
    public void Open_OfUnknown_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => LayoutTemplates.Open(SlideLayoutType.Unknown));
    }

    private static string Describe(XElement marker)
    {
        return ((string?)marker.Attribute("type") ?? "obj") + ((string?)marker.Attribute("orient") == "vert" ? "|" : string.Empty);
    }

    private static void AssertFrames(XElement layout, string token)
    {
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        var frames = new List<(long X, long Y, long Right, long Bottom)>();
        foreach (XElement frame in layout.Descendants(a + "xfrm").Where(f => f.Parent!.Name == s_p + "spPr"))
        {
            long x = (long)frame.Element(a + "off")!.Attribute("x")!;
            long y = (long)frame.Element(a + "off")!.Attribute("y")!;
            long right = x + (long)frame.Element(a + "ext")!.Attribute("cx")!;
            long bottom = y + (long)frame.Element(a + "ext")!.Attribute("cy")!;
            Assert.IsTrue(x >= 609_600 && y >= 0 && right <= 12_192_000 - 609_600 && bottom <= 6_858_000, token);
            Assert.IsFalse(frames.Any(o => x < o.Right && o.X < right && y < o.Bottom && o.Y < bottom), token + " has overlapping placeholders.");
            frames.Add((x, y, right, bottom));
        }
    }

    private static XElement Load(SlideLayoutType type)
    {
        using Stream stream = LayoutTemplates.Open(type);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader);
    }
}
