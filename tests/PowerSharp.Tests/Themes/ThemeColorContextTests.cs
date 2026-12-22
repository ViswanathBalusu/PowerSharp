// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of the color context of a page (T08.02.04, FR-THM-105 to FR-THM-107, FR-THM-123, FR-THM-124); the rules are those of spec 08 section 6.3.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-105")]
[Requirement("FR-THM-106")]
[Requirement("FR-THM-107")]
[Requirement("FR-THM-123")]
[Requirement("FR-THM-124")]
public sealed class ThemeColorContextTests
{
    // One distinct color per slot, in slot order.
    private static readonly string[] s_slots =
        ["101010", "F0F0F0", "202020", "E0E0E0", "A10000", "00A200", "0000A3", "A4A400", "00A5A5", "A600A6", "0707B7", "580858"];

    [TestMethod]
    public void EveryName_UnderTheDefaultAndTheInvertedMap()
    {
        EffectiveThemeDeck deck = Deck();
        SchemeColor[] names =
        [
            SchemeColor.Background1, SchemeColor.Text1, SchemeColor.Background2, SchemeColor.Text2,
            SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3, SchemeColor.Accent4, SchemeColor.Accent5, SchemeColor.Accent6,
            SchemeColor.Hyperlink, SchemeColor.FollowedHyperlink, SchemeColor.Dark1, SchemeColor.Light1, SchemeColor.Dark2, SchemeColor.Light2,
        ];
        int[] plain = [1, 0, 3, 2, 4, 5, 6, 7, 8, 9, 10, 11, 0, 1, 2, 3];
        int[] inverted = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 0, 1, 2, 3];

        foreach ((ColorMap map, int[] expected) in new[] { (ColorMap.Default, plain), (ColorMap.Inverted, inverted) })
        {
            deck.Master.ColorMap = map;
            EffectiveTheme theme = deck.Slide.GetEffectiveTheme();
            for (int i = 0; i < names.Length; i++)
            {
                Assert.AreEqual(Rgb(s_slots[expected[i]]), theme.Resolve(ColorSpec.FromScheme(names[i])), names[i].ToString());
                Assert.AreEqual(theme.Resolve(ColorSpec.FromScheme(names[i])), ColorResolver.Resolve(ColorSpec.FromScheme(names[i]), theme));
            }

            EffectiveColorScheme scheme = theme.GetColorScheme();
            for (int i = 0; i < s_slots.Length; i++)
            {
                Assert.AreEqual(Rgb(s_slots[i]), scheme[(ThemeColorSlot)i]);
            }

            for (int i = 0; i < names.Length; i++)
            {
                Assert.AreEqual(Rgb(s_slots[expected[i]]), scheme[names[i]]);
            }

            Assert.AreEqual(Rgb(s_slots[expected[0]]), scheme.Background1);
        }

        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void PlaceholderColor_InScope_ResolvesThroughTheMap()
    {
        EffectiveThemeDeck deck = Deck();
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        EffectiveTheme scoped = theme.WithPlaceholderColor(ColorSpec.FromScheme(SchemeColor.Background1));

        Assert.AreEqual(Rgb(s_slots[1]), scoped.Resolve(ColorSpec.FromScheme(SchemeColor.PlaceholderColor)));
        Assert.AreEqual(Rgb("123456"), theme.WithPlaceholderColor(ColorSpec.FromSrgb(0x12, 0x34, 0x56)).Resolve(ColorSpec.FromScheme(SchemeColor.PlaceholderColor)));
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void PlaceholderColor_WithoutScope_IsTextOne_ReportedOncePerPage()
    {
        EffectiveThemeDeck deck = Deck();
        var placeholder = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);

        Assert.AreEqual(Rgb(s_slots[0]), deck.Slide.GetEffectiveTheme().Resolve(placeholder));
        Assert.AreEqual(Rgb(s_slots[0]), deck.Slide.GetEffectiveTheme().Resolve(placeholder));
        deck.Sink.AssertCodes("PS0809");
        _ = deck.Layout.GetEffectiveTheme().Resolve(placeholder);
        deck.Sink.AssertCodes("PS0809", "PS0809");
    }

    [TestMethod]
    public void PlaceholderColor_InThePlaceholderColor_IsTextOne()
    {
        EffectiveThemeDeck deck = Deck();
        var placeholder = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);
        EffectiveTheme scoped = deck.Slide.GetEffectiveTheme().WithPlaceholderColor(placeholder);

        Assert.AreEqual(Rgb(s_slots[0]), scoped.Resolve(placeholder));
        deck.Sink.AssertCodes("PS0809");
    }

    [TestMethod]
    public void SystemColor_PrefersTheStoredColor()
    {
        EffectiveTheme theme = Deck().Slide.GetEffectiveTheme();

        Assert.IsTrue(theme.SystemColors.PreferLastColor);
        Assert.AreEqual(Rgb("010203"), theme.Resolve(ColorSpec.FromSystem(SystemColor.Window, new Rgb24(1, 2, 3))));
        Assert.AreEqual(Rgb("FFFFFF"), theme.Resolve(ColorSpec.FromSystem(SystemColor.Window)));
    }

    [TestMethod]
    public void Explain_TellsNameSlotLevelsPlaceholderAndSteps()
    {
        EffectiveThemeDeck deck = Deck();
        deck.Layout.ColorMapOverride = ColorMap.Inverted;
        var reference = ColorSpec.FromScheme(SchemeColor.Background1);
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme().WithPlaceholderColor(reference);

        ThemeColorExplanation explanation = theme.Explain(ColorSpec.FromScheme(SchemeColor.PlaceholderColor).Darker(Ratio.FromPercent(50)));

        Assert.AreEqual(SchemeColor.PlaceholderColor, explanation.Name);
        Assert.AreEqual(ThemeColorSlot.Dark1, explanation.Slot);
        Assert.AreEqual(SourceLevel.Layout, explanation.ColorMapSource);
        Assert.AreEqual(SourceLevel.Master, explanation.ColorsSource);
        Assert.AreSame(reference, explanation.PlaceholderColor);
        Assert.IsFalse(explanation.IsPlaceholderColorMissing);
        Assert.IsTrue(explanation.Resolution.Steps.Any(step => step.Transform is not null));
        Assert.IsNull(theme.Explain(ColorSpec.FromSrgb(1, 2, 3)).Slot);
    }

    private static EffectiveThemeDeck Deck()
    {
        var deck = new EffectiveThemeDeck();
        for (int i = 0; i < s_slots.Length; i++)
        {
            deck.Master.Theme.Colors[(ThemeColorSlot)i] = ColorSpec.FromHex(s_slots[i]);
        }

        return deck;
    }

    private static ColorF Rgb(string hex)
    {
        return ColorResolver.Resolve(ColorSpec.FromHex(hex), new NoTheme());
    }

    private sealed class NoTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }
}
