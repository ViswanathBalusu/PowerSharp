// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;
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

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TheDefaultTemplate_GivesEachMastersColorsInSlotOrderAndItsFonts()
    {
        using var deck = Presentation.Create();

        TemplateTheme theme = deck.DescribeTemplate().Themes.Single();

        CollectionAssert.AreEqual(Enum.GetValues<ThemeColorSlot>(), theme.Colors.Select(static color => color.Slot).ToArray());
        Assert.AreEqual(deck.Masters[0].Theme.Fonts.Major.Latin.Typeface, theme.Major.Latin);
        Assert.AreEqual(deck.Masters[0].Theme.Fonts.Minor.Latin.Typeface, theme.Minor.Latin);
        Assert.AreEqual(TemplateViewWriter.ToJson(deck.DescribeTemplate()), TemplateViewWriter.ToJson(deck.DescribeTemplate()));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("default")]
    [DataRow("header-footer-notes")]
    public void TheThemesOfATemplate_MatchTheGolden(string name)
    {
        using Presentation deck = name == "default" ? Presentation.Create() : ObjectDecks.Load(ObjectDecks.Fixture(name));

        using var document = JsonDocument.Parse(TemplateViewWriter.ToJson(deck.DescribeTemplate()));

        Snapshot.Match(document.RootElement.GetProperty("themes").GetRawText(), name, ".json");
    }
}
