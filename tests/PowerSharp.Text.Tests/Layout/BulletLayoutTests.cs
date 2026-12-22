// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Bullets and automatic-number labels (T12.05.05, FR-LYT-199). At 10 pt a letter of the test font is 5 pt wide. The positions of
/// PowerPoint were measured in PowerPoint 16.0 build 20625 (Windows, Office Home and Business 2019). Sizes that follow the text or are a
/// percentage, and the labels of the numbering schemes, are resolved before layout: a bullet arrives with its size and text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BulletLayoutTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdXVI.", 500), ("\u05D0\u05D1", 500));

    [TestMethod]
    [Requirement("FR-LYT-199")]
    [DataRow(10f, 1f, 5f)]
    [DataRow(20f, 1f, 10f)]
    [DataRow(20f, 0.5f, 5f)]
    public void ALabelHasItsSizeTimesTheFontScale(float size, float scale, float expected)
    {
        BulletBox box = Layout(Text("a", size), new LayoutParagraphStyle(), scale)!;

        Assert.AreEqual(expected, box.WidthPt, 1e-3f);
        Assert.AreEqual(7, box.StyleKey);
    }

    [TestMethod]
    [Requirement("FR-LYT-199")]
    [DataRow(36f, -36f, "a", 0f, 36f, 36f)]
    [DataRow(10f, -10f, "XVI.XVI.", 0f, 40f, 72f)]
    [DataRow(30f, 0f, "a", 30f, 35f, 72f)]
    [DataRow(0f, 20f, "a", 0f, 20f, 72f)]
    public void TheTextFollowsTheBulletOrTheMargin(float margin, float indent, string label, float bulletStart, float textStart, float specified)
    {
        var style = new LayoutParagraphStyle { MarginLeftPt = margin, IndentPt = indent };
        BulletBox box = Layout(Text(label, 10), style)!;

        LineAreas areas = Indents.Create(style, 300, box);

        Assert.AreEqual(bulletStart, box.StartPt);
        Assert.AreEqual(textStart, areas.First.StartPt, 1e-3f);
        Assert.AreEqual(margin, areas.Following.StartPt);

        BulletBox other = Layout(Text(label, 10), style, rules: TextLayoutRules.Specification)!;
        Assert.AreEqual(Math.Max(0, margin + indent), other.StartPt);
        Assert.AreEqual(specified, Indents.Create(style, 300, other, TextLayoutRules.Specification).First.StartPt, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-199")]
    public void APictureKeepsItsAspectRatio()
    {
        var bullet = new LayoutBullet { Kind = LayoutBulletKind.Picture, Style = Style("Latin", size: 16) with { StyleKey = 7 }, PictureId = 3, PictureAspectRatio = 2 };

        BulletBox box = Layout(bullet, new LayoutParagraphStyle())!;
        BulletBox other = Layout(bullet, new LayoutParagraphStyle(), rules: TextLayoutRules.Specification)!;

        Assert.AreEqual((3, 11f, 22f), (box.PictureId, box.HeightPt, box.WidthPt));
        Assert.AreEqual((16f, 32f), (other.HeightPt, other.WidthPt));
        Assert.IsNull(box.Label);
    }

    [TestMethod]
    [Requirement("FR-LYT-199")]
    public void RightToLeft_TheBulletIsOnTheStartSide_AndItsLabelHasTheDirectionOfTheParagraph()
    {
        var style = new LayoutParagraphStyle { RightToLeft = true, MarginLeftPt = 36, IndentPt = -36 };

        BulletBox box = Layout(Text("\u05D0.", 10), style)!;

        Assert.AreEqual(0f, box.StartPt);
        Assert.AreEqual(36f, Indents.Create(style, 300, box).First.StartPt);
        Assert.AreEqual(1, box.Label!.Paragraph.Bidi.ParagraphLevel);
    }

    [TestMethod]
    [Requirement("FR-LYT-199")]
    public void NoBulletAndNoText_GiveNoBox()
    {
        Assert.IsNull(Layout(null, new LayoutParagraphStyle()));
        Assert.IsNull(Layout(Text(string.Empty, 10), new LayoutParagraphStyle()));
    }

    private static LayoutBullet Text(string label, float size)
    {
        return new LayoutBullet { Kind = LayoutBulletKind.Text, Text = label, LogicalText = label, Style = Style("Latin", size: size) with { StyleKey = 7 } };
    }

    private static BulletBox? Layout(LayoutBullet? bullet, LayoutParagraphStyle style, float scale = 1, TextLayoutRules rules = TextLayoutRules.PowerPoint)
    {
        using FontProvider provider = Provider(s_font);
        LayoutParagraph paragraph = Paragraph(style, ("a", Style("Latin"))) with { Bullet = bullet };
        return new BulletLayout(Itemizer(provider), new ParagraphShaper(provider)).Layout(paragraph, scale, rules);
    }
}
