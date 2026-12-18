// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Tests of the blend mode names and the page groups (T27.05.04, spec 27 FR-PDF-093, FR-PDF-098): each of the 16 blend modes has its PDF name
/// in the ExtGState of the layer, in a scene that lays all of them out in a grid, and a page carries <c>/Group &lt;&lt; /S /Transparency /CS /DeviceRGB
/// &gt;&gt;</c> exactly when it uses transparency itself or through a Form XObject or pattern it draws. The names are the standard names of
/// ISO 32000-2 section 11.3.5 (Tables 134 and 135), written out by hand, and the page group is Table 31 of section 7.7.3.3 with the group of Table 147.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlendModeTests
{
    // The standard names in the order of the enumeration, which is the order of the specification: the 11 separable modes, then the 4 non-separable ones.
    private static readonly string[] s_names =
    [
        "Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "ColorDodge", "ColorBurn", "HardLight", "SoftLight", "Difference", "Exclusion",
        "Hue", "Saturation", "Color", "Luminosity",
    ];

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly ColorF s_blue = new(0, 0, 1, 1);

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static void TwoFills(DisplayListBuilder builder)
    {
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
    }

    private static DisplayList Layer(LayerParams layer)
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(layer);
        TwoFills(builder);
        builder.PopLayer();
        return builder.Build();
    }

    // The names ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-093")]
    public void NameOf_MapsEachOfTheSixteenModesToItsStandardName()
    {
        Assert.HasCount(BlendModeMap.Count, s_names);
        Assert.HasCount(BlendModeMap.Count, Enum.GetValues<BlendMode>());
        for (int mode = 0; mode < s_names.Length; mode++)
        {
            Assert.AreEqual(s_names[mode], Encoding.ASCII.GetString(BlendModeMap.NameOf((BlendMode)mode)), "mode " + mode);
        }

        // One to one: no two modes share a name.
        Assert.HasCount(BlendModeMap.Count, s_names.Distinct());
    }

    [TestMethod]
    [Requirement("FR-PDF-093")]
    [DataRow(-1)]
    [DataRow(16)]
    [DataRow(255)]
    public void NameOf_RefusesAModeThatIsNotDefined(int mode)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BlendModeMap.NameOf((BlendMode)mode));
    }

    [TestMethod]
    [Requirement("FR-PDF-093")]
    [Requirement("FR-PDF-090")]
    public void ExtGState_NamesEveryMode_WithTheNamesOfTheMap()
    {
        var objects = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry states = new(writer);
            for (int mode = 0; mode < s_names.Length; mode++)
            {
                int number = states.GetState(new ExtGStateParameters(10_000, 10_000, (BlendMode)mode));

                // Object 3 is the first number a document hands out after the reserved ones; the states come in order.
                Assert.AreEqual(3 + mode, number);
            }
        });

        for (int mode = 0; mode < s_names.Length; mode++)
        {
            Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1/BM/" + s_names[mode] + ">>", objects[3 + mode]);
        }
    }

    // The 16-mode grid ---------------------------------------------------------------------------------------------------------------------

    // A grid of 16 cells, one for each mode, over a gray backdrop: a layer of two overlapping fills with the mode of the cell (the Normal cell is half
    // transparent so that its layer is a group too), each translated to its cell.
    private static DisplayList Grid()
    {
        DisplayListBuilder builder = new(new SizeF(400, 400));
        builder.FillPath(builder.AddPath(Rect(0, 0, 400, 400)), builder.AddPaint(new SolidPaint(new ColorF(0.5f, 0.5f, 0.5f, 1))));
        for (int mode = 0; mode < 16; mode++)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(100 * (mode % 4), 100 * (mode / 4)));
            builder.PushLayer(new LayerParams(mode == 0 ? 0.5f : 1f, (BlendMode)mode));
            builder.FillPath(builder.AddPath(Rect(10, 10, 50, 50)), builder.AddPaint(new SolidPaint(s_red)));
            builder.FillPath(builder.AddPath(Rect(30, 30, 50, 50)), builder.AddPaint(new SolidPaint(s_blue)));
            builder.PopLayer();
            builder.PopTransform();
        }

        return builder.Build();
    }

    [TestMethod]
    [Requirement("FR-PDF-093")]
    [Requirement("FR-PDF-091")]
    public void SixteenModeGrid_WritesOneGroupForEveryCell_AndEveryNonNormalNameOnce()
    {
        string text = PageGroupFiles.Text(PageGroupFiles.Export([Grid()]));

        // 16 layers, 16 groups. The Normal cell has the opacity 0.5 and no /BM; the 15 other cells have the opacity 1 and one blend mode each.
        Assert.AreEqual(16, CountOf(text, "/Subtype/Form"));
        Assert.AreEqual(15, CountOf(text, "/BM/"));
        Assert.AreEqual(0, CountOf(text, "/BM/Normal"));
        Assert.Contains("<</Type/ExtGState/CA 0.5/ca 0.5>>", text);
        for (int mode = 1; mode < s_names.Length; mode++)
        {
            Assert.AreEqual(1, CountOf(text, "<</Type/ExtGState/CA 1/ca 1/BM/" + s_names[mode] + ">>"), s_names[mode]);
        }

        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-093")]
    public void SixteenModeGrid_InvokesEachGroupWithItsState_UnderItsCellTransform()
    {
        string text = PageGroupFiles.Text(PageGroupFiles.Export([Grid()]));

        // The page content, in the cell order: the backdrop, then for each cell q, cm, q, gs, Do, Q, Q. A page names its resources in the order of
        // first use, so the cell k (from 0) has /Xk+1 for its group and, as every cell but the first has its own ExtGState, /GSk+1 for its state.
        Assert.Contains("q\n1 0 0 1 100 0 cm\nq\n/GS2 gs\n/X2 Do\nQ\nQ\n", text);
        Assert.Contains("q\n1 0 0 1 300 300 cm\nq\n/GS16 gs\n/X16 Do\nQ\nQ\n", text);
    }

    // The page group ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageWithoutTransparency_HasNoGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        TwoFills(builder);

        string text = PageGroupFiles.Text(PageGroupFiles.Export([builder.Build()]));

        Assert.IsFalse(PageGroupFiles.PageHasGroup(text, 0));
        Assert.DoesNotContain("/Group", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    [Requirement("FR-PDF-092")]
    public void PageWithAnElidedLayer_HasNoGroup()
    {
        // An opaque, Normal layer is written in place (FR-PDF-092): nothing of it is transparent.
        string text = PageGroupFiles.Text(PageGroupFiles.Export([Layer(new LayerParams(1f))]));

        Assert.IsFalse(PageGroupFiles.PageHasGroup(text, 0));
        Assert.DoesNotContain("/Group", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageWithAnOpacityLayer_HasTheGroup_WithExactlyTheKeysOfTheSpecification()
    {
        string text = PageGroupFiles.Text(PageGroupFiles.Export([Layer(new LayerParams(0.5f))]));

        // The page group has no /I and no /K: they default to false, and the page is not a group that something is composited in.
        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0));
        Assert.Contains("/Group<</S/Transparency/CS/DeviceRGB>>", PageGroupFiles.PageDictionaries(text)[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    [Requirement("FR-PDF-093")]
    public void PageWithABlendMode_HasTheGroup()
    {
        string text = PageGroupFiles.Text(PageGroupFiles.Export([Layer(new LayerParams(1f, BlendMode.Multiply))]));

        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageWithAnIsolatedGroupThatNeedsNoExtGState_HasTheGroup()
    {
        // An isolated opaque layer that holds a blending layer is kept as a group without an ExtGState; the group is transparency all the same.
        DisplayListBuilder builder = new(s_pageSize);
        builder.PushLayer(new LayerParams(1f, isolated: true));
        builder.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        builder.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        builder.PopLayer();
        builder.PopLayer();

        string text = PageGroupFiles.Text(PageGroupFiles.Export([builder.Build()]));

        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageGroup_BelongsToThePageThatUsesTransparency_AndDoesNotLeakToTheNext()
    {
        DisplayListBuilder plain = new(s_pageSize);
        TwoFills(plain);

        string text = PageGroupFiles.Text(PageGroupFiles.Export([plain.Build(), Layer(new LayerParams(0.5f)), plain.Build(), Layer(new LayerParams(1f, BlendMode.Screen))]));

        Assert.AreEqual("False,True,False,True", string.Join(',', Enumerable.Range(0, 4).Select(page => PageGroupFiles.PageHasGroup(text, page))));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    [DataRow(false)]
    [DataRow(true)]
    public void PageThatDrawsASharedFormXObjectWithTransparency_HasTheGroup_OnEveryPageThatDrawsIt(bool prePass)
    {
        // A page that draws a sub-list with a half transparent layer, and a page without transparency. The page of the sub-list is drawn three times
        // among them: with the pre-pass the sub-list is a Form XObject from the first page on; without it the first page inlines it and the later
        // pages draw the Form XObject, which holds the group in its own resources. No page paints a transparent thing itself except the first one
        // without the pre-pass.
        DisplayListBuilder builder = new(s_pageSize);
        builder.DrawList(TransparentSubList(builder));
        DisplayList transparent = builder.Build();
        DisplayListBuilder plain = new(s_pageSize);
        TwoFills(plain);
        DisplayList opaque = plain.Build();

        string text = PageGroupFiles.Text(PageGroupFiles.Export([transparent, transparent, opaque, transparent], prePass));

        Assert.AreEqual("True,True,False,True", string.Join(',', Enumerable.Range(0, 4).Select(page => PageGroupFiles.PageHasGroup(text, page))));
        Assert.AreEqual(prePass ? 2 : 3, CountOf(text, "/Subtype/Form"));
    }
    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageThatDrawsAnInlinedSubListWithTransparency_HasTheGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        builder.DrawList(TransparentSubList(builder));

        string text = PageGroupFiles.Text(PageGroupFiles.Export([builder.Build()]));

        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageThatDrawsASharedFormXObjectWithoutTransparency_HasNoGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        SubListId id = sub.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id, Matrix3x2.CreateTranslation(100, 0));

        string text = PageGroupFiles.Text(PageGroupFiles.Export([builder.Build()]));

        Assert.AreEqual(1, CountOf(text, "/Subtype/Form"));
        Assert.IsFalse(PageGroupFiles.PageHasGroup(text, 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageThatPaintsWithAPatternWithTransparencyInItsTile_HasTheGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId tile = TransparentSubList(builder);
        builder.FillPath(builder.AddPath(Rect(10, 10, 100, 50)), builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0, 0, 60, 40))));

        string text = PageGroupFiles.Text(PageGroupFiles.Export([builder.Build()]));

        Assert.Contains("/PatternType 1", text);
        Assert.IsTrue(PageGroupFiles.PageHasGroup(text, 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-098")]
    public void PageThatPaintsWithAPatternWithoutTransparency_HasNoGroup()
    {
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(builder.AddPath(Rect(0, 0, 4, 4)), builder.AddPaint(new SolidPaint(s_blue)));
        SubListId tile = sub.EndSubList();
        builder.FillPath(builder.AddPath(Rect(10, 10, 100, 50)), builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0, 0, 8, 8))));

        string text = PageGroupFiles.Text(PageGroupFiles.Export([builder.Build()]));

        Assert.Contains("/PatternType 1", text);
        Assert.IsFalse(PageGroupFiles.PageHasGroup(text, 0));
    }

    // A sub-list that holds a layer with the opacity 0.5 and two fills.
    private static SubListId TransparentSubList(DisplayListBuilder builder)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(new LayerParams(0.5f));
        sub.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(s_red)));
        sub.FillPath(builder.AddPath(Rect(20, 15, 30, 20)), builder.AddPaint(new SolidPaint(s_blue)));
        sub.PopLayer();
        return sub.EndSubList();
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
