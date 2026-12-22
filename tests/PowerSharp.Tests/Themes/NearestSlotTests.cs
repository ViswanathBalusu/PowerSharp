// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of <see cref="EffectiveTheme.NearestSlot"/> (T08.02.07, FR-THM-127).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-127")]
public sealed class NearestSlotTests
{
    [TestMethod]
    public void Exact_Near_AndTied()
    {
        var deck = new EffectiveThemeDeck();
        deck.Master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
        deck.Master.Theme.Colors.Accent2 = ColorSpec.FromSrgb(0x00, 0xFF, 0x00);
        deck.Master.Theme.Colors.Accent3 = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        Assert.AreEqual((SchemeColor.Accent2, 0.0), theme.NearestSlot(new ColorF(0f, 1f, 0f, 1f)));
        (SchemeColor near, double distance) = theme.NearestSlot(new ColorF(0f, 0.97f, 0f, 1f));
        Assert.AreEqual(SchemeColor.Accent2, near);
        Assert.IsTrue(distance is > 0.0 and < 3.0, distance.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(SchemeColor.Accent1, theme.NearestSlot(new ColorF(1f, 0f, 0f, 1f)).Slot, "Of two equal slots the earlier name wins.");
    }

    [TestMethod]
    public void InvertedMap_ChangesTheName()
    {
        var deck = new EffectiveThemeDeck();
        var black = new ColorF(0f, 0f, 0f, 1f);

        Assert.AreEqual(SchemeColor.Text1, deck.Slide.GetEffectiveTheme().NearestSlot(black).Slot);
        deck.Master.ColorMap = ColorMap.Inverted;
        Assert.AreEqual(SchemeColor.Background1, deck.Slide.GetEffectiveTheme().NearestSlot(black).Slot);
    }
}
