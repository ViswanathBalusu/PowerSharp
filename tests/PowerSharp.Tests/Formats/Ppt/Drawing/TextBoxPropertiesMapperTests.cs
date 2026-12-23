// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.RichText;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The frame of the text (T22.09.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextBoxPropertiesMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-145")]
    public void Insets_AreDeclaredWhenTheyDifferFromTheDefaults()
    {
        TextBodyProperties text = Map(false, (0x0081, 91440), (0x0082, 100), (0x0083, 200), (0x0084, 45720));

        Assert.IsNull(text.InsetLeft);
        Assert.AreEqual(100, text.InsetTop!.Value.Emu);
        Assert.AreEqual(200, text.InsetRight!.Value.Emu);
        Assert.IsNull(text.InsetBottom);

        // A placeholder may have another inset on its master.
        Assert.AreEqual(91440, Map(true, (0x0081, 91440)).InsetLeft!.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    public void AutomaticMargins_HideTheStatedOnes()
    {
        Assert.IsNull(Map(false, (0x0081, 100), (0x00BF, 0x00080008)).InsetLeft);
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    [DataRow(0, TextWrapping.Square)]
    [DataRow(1, TextWrapping.Square)]
    [DataRow(2, TextWrapping.None)]
    [DataRow(3, TextWrapping.Square)]
    [DataRow(4, TextWrapping.Square)]
    public void Wrap_IsSquareOrNone(int value, TextWrapping wrap)
    {
        Assert.AreEqual(wrap, Map(false, (0x0085, value)).Wrap);
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    [DataRow(0, TextAnchor.Top, false)]
    [DataRow(1, TextAnchor.Center, false)]
    [DataRow(2, TextAnchor.Bottom, false)]
    [DataRow(3, TextAnchor.Top, true)]
    [DataRow(4, TextAnchor.Center, true)]
    [DataRow(5, TextAnchor.Bottom, true)]
    [DataRow(6, TextAnchor.Top, false)]
    [DataRow(7, TextAnchor.Bottom, false)]
    [DataRow(8, TextAnchor.Top, true)]
    [DataRow(9, TextAnchor.Bottom, true)]
    public void Anchor_HasACenteredForm(int value, TextAnchor anchor, bool isCentered)
    {
        TextBodyProperties text = Map(false, (0x0087, value));

        Assert.AreEqual((anchor, isCentered), (text.Anchor, text.AnchorCenter));
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    [DataRow(0, VerticalTextKind.Horizontal)]
    [DataRow(1, VerticalTextKind.Vertical)]
    [DataRow(2, VerticalTextKind.Vertical270)]
    [DataRow(3, VerticalTextKind.EastAsianVertical)]
    [DataRow(4, VerticalTextKind.Horizontal)]
    [DataRow(5, VerticalTextKind.WordArtVertical)]
    public void Flow_IsTheDirection(int value, VerticalTextKind kind)
    {
        Assert.AreEqual(kind, Map(false, (0x0088, value)).VerticalType);
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    public void FontDirection_TurnsTheText()
    {
        Assert.AreEqual(90 * 60000, Map(false, (0x0089, 1)).Rotation!.Value.Units);
        Assert.AreEqual(270 * 60000, Map(false, (0x0089, 3)).Rotation!.Value.Units);
        Assert.IsNull(Map(false, (0x0089, 4)).Rotation);
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    public void FitShapeToText_IsAnAutofit()
    {
        Assert.AreEqual(new Autofit.Shape(), Map(false, (0x00BF, 0x00020002)).Autofit);
        Assert.IsNull(Map(false, (0x00BF, 0x00020000)).Autofit);
        Assert.AreEqual(new Autofit.None(), Map(true, (0x00BF, 0x00020000)).Autofit);
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    public void NothingStated_DeclaresNothing()
    {
        TextBodyProperties text = Map(false);

        Assert.IsNull(text.InsetLeft);
        Assert.IsNull(text.Wrap);
        Assert.IsNull(text.Anchor);
        Assert.IsNull(text.VerticalType);
        Assert.IsNull(text.Autofit);
    }

    private static TextBodyProperties Map(bool isPlaceholder, params (ushort Id, object Value)[] properties)
    {
        var target = new TextBodyProperties();
        TextBoxPropertiesMapper.Apply(F.Format(1, isPlaceholder, properties).Properties, isPlaceholder, target);
        return target;
    }
}
