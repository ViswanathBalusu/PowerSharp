// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>The style reference types (T08.03.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-140")]
public sealed class StyleReferenceTests
{
    [TestMethod]
    public void References_CompareByValue()
    {
        var first = new StyleMatrixReference(2, ColorSpec.FromScheme(SchemeColor.Accent1));
        var font = new FontReference(ThemeFontCollectionIndex.Major, null);

        Assert.AreEqual(first, new StyleMatrixReference(2, ColorSpec.FromScheme(SchemeColor.Accent1)));
        Assert.AreNotEqual(first, first with { Color = null });
        Assert.AreNotEqual(first, first with { Index = 3 });
        Assert.AreEqual(font, new FontReference(ThemeFontCollectionIndex.Major, null));
        Assert.AreNotEqual(font, font with { Collection = ThemeFontCollectionIndex.Minor });
    }

    [TestMethod]
    public void ANewStyle_RefersToNothing()
    {
        var style = new ShapeStyleReference();

        Assert.AreEqual(new StyleMatrixReference(0, null), style.Line);
        Assert.AreEqual(new StyleMatrixReference(0, null), style.Fill);
        Assert.AreEqual(new StyleMatrixReference(0, null), style.Effect);
        Assert.AreEqual(new FontReference(ThemeFontCollectionIndex.None, null), style.Font);
    }

    [TestMethod]
    public void Values_OutsideTheirRange_AreRefused()
    {
        var style = new ShapeStyleReference();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => style.Line = new StyleMatrixReference(-1, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => style.Font = new FontReference((ThemeFontCollectionIndex)3, null));
    }

    [TestMethod]
    public void AStyle_HasOneOwner_AndCopiesDetached()
    {
        var shape = new AutoShape();
        var style = new ShapeStyleReference { Fill = new StyleMatrixReference(1, ColorSpec.FromScheme(SchemeColor.Accent2)) };
        shape.Style = style;

        Assert.AreSame(shape, style.Parent);
        Assert.ThrowsExactly<InvalidOperationException>(() => new Connector().Style = style);
        ShapeStyleReference copy = style.Copy();
        Assert.IsNull(copy.Parent);
        Assert.AreEqual(style.Fill, copy.Fill);
        var picture = new PictureFrame { Style = copy };
        Assert.AreSame(copy, picture.Style);

        shape.Style = null;
        Assert.IsNull(style.Parent);
    }
}
