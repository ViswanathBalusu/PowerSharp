// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of the color variants in the TemplateView (T08.14.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-204")]
public sealed class TemplateViewThemeTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TheDarkVariantOfTheDefaultTheme_IsListed()
    {
        using var deck = Presentation.Create();

        TemplateTheme theme = deck.DescribeTemplate().Themes.Single();
        TemplateColorVariant variant = theme.Variants.Single();
        ExtraColorScheme expected = deck.Masters[0].Theme.ExtraColorSchemes[0];

        Assert.AreEqual(expected.Name, variant.Name);
        Assert.HasCount(12, variant.Colors);
        Assert.AreEqual(ThemeColorSlot.Dark1, variant.Colors[0].Slot);
        CollectionAssert.AreNotEqual(theme.Colors.ToArray(), variant.Colors.ToArray());
    }
}
