// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of the conversion of literal colors to theme references (T08.08.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-203")]
public sealed class ThemeColorConverterTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void LiteralsNearASlot_BecomeReferencesThatReproduceThem()
    {
        using var deck = Presentation.Create();
        SlideMaster master = deck.Masters[0];
        master.Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromHex("3A7D44");
        EffectiveTheme theme = master.GetEffectiveTheme();
        var converter = new ThemeColorConverter(theme, 2);

        foreach (string literal in (string[])["3A7D44", "3B7E45", "3A7D43"])
        {
            ColorSpec? reference = converter.Convert(ColorSpec.FromHex(literal));

            Assert.IsNotNull(reference, literal);
            Assert.AreEqual(SchemeColor.Accent1, reference.Scheme);
            Assert.IsLessThanOrEqualTo(0.5, ColorMetrics.DeltaE2000(theme.Resolve(reference), theme.Resolve(ColorSpec.FromHex(literal))), literal);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Transparency_IsKept_AndOtherColorsStay()
    {
        using var deck = Presentation.Create();
        SlideMaster master = deck.Masters[0];
        master.Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromHex("3A7D44");
        var converter = new ThemeColorConverter(master.GetEffectiveTheme(), 2);

        ColorSpec? half = converter.Convert(ColorSpec.FromHex("3A7D44").WithAlpha(new Ratio(50_000)));

        Assert.AreEqual(ColorTransformKind.Alpha, half!.Transforms[^1].Kind);
        Assert.IsNull(converter.Convert(ColorSpec.FromHex("FF00AA")));
        Assert.IsNull(converter.Convert(ColorSpec.FromScheme(SchemeColor.Accent2)));
    }
}
