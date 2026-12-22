// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>The style level of the text chain of a shape (T08.03.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-144")]
public sealed class FontReferenceDefaultsTests
{
    [TestMethod]
    [DataRow(ThemeFontCollectionIndex.Major, ThemeFontRef.MajorLatin, ThemeFontRef.MajorEastAsian, ThemeFontRef.MajorComplexScript)]
    [DataRow(ThemeFontCollectionIndex.Minor, ThemeFontRef.MinorLatin, ThemeFontRef.MinorEastAsian, ThemeFontRef.MinorComplexScript)]
    [DataRow(ThemeFontCollectionIndex.None, null, null, null)]
    public void AStyledShape_GivesItsCollectionAndColor(ThemeFontCollectionIndex collection, ThemeFontRef? latin, ThemeFontRef? eastAsian, ThemeFontRef? complex)
    {
        var color = ColorSpec.FromScheme(SchemeColor.Light1);
        var shape = new AutoShape { Style = new ShapeStyleReference { Font = new FontReference(collection, color) } };

        ShapeFontDefaults defaults = EffectiveTheme.GetFontDefaults(shape)!.Value;

        Assert.AreEqual(new ShapeFontDefaults(latin, eastAsian, complex, color), defaults);
    }

    [TestMethod]
    public void AShapeWithoutAStyle_GivesNothing()
    {
        Assert.IsNull(EffectiveTheme.GetFontDefaults(new AutoShape()));
        Assert.IsNull(EffectiveTheme.GetFontDefaults(new GroupShape()));
    }
}
