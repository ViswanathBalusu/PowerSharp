// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>The style matrix index rules of spec 08 section 6.4 (T08.03.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-141")]
[Requirement("FR-THM-143")]
public sealed class StyleMatrixTests
{
    // The position in the list that each index selects, in lists of three; -1 for nothing. The last column is whether PS0804 is due.
    [TestMethod]
    [DataRow(0, false, -1, false)]
    [DataRow(1, false, 0, false)]
    [DataRow(3, false, 2, false)]
    [DataRow(4, false, 2, true)]
    [DataRow(999, false, 2, true)]
    [DataRow(1000, false, -1, true)]
    [DataRow(1001, true, 0, false)]
    [DataRow(1003, true, 2, false)]
    [DataRow(1004, true, 2, true)]
    public void FillAndBackgroundIndexes_SelectTheirEntry(int index, bool background, int position, bool reported)
    {
        (EffectiveThemeDeck deck, FormatScheme formats) = Deck();
        IReadOnlyList<Fill> list = background ? formats.BackgroundFillStyles : formats.FillStyles;
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        Fill? expected = position < 0 ? null : list[position];
        Assert.AreEqual(expected, theme.GetFillStyle(index, null));
        Assert.AreEqual(expected, theme.GetBackgroundStyle(index, null));
        Assert.AreEqual(reported, deck.Sink.Diagnostics.Any(static d => d.Code.Value == "PS0804"));
    }

    [TestMethod]
    [Requirement("FR-THM-142")]
    [DataRow(0, -1, false)]
    [DataRow(1, 0, false)]
    [DataRow(3, 2, false)]
    [DataRow(4, 2, true)]
    [DataRow(1000, 2, true)]
    [DataRow(1001, 2, true)]
    public void LineAndEffectIndexes_SelectTheirEntry(int index, int position, bool reported)
    {
        (EffectiveThemeDeck deck, FormatScheme formats) = Deck();
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        Assert.AreEqual(position < 0 ? null : formats.LineStyles[position], theme.GetLineStyle(index, null));
        Assert.AreEqual(position < 0 ? null : formats.EffectStyles[position], theme.GetEffectStyle(index, null));
        Assert.AreEqual(reported, deck.Sink.Diagnostics.Any(static d => d.Code.Value == "PS0804"));
    }

    [TestMethod]
    public void ANegativeIndex_IsRefused()
    {
        EffectiveTheme theme = Deck().Deck.Slide.GetEffectiveTheme();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => theme.GetFillStyle(-1, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => theme.GetLineStyle(-1, null));
    }

    // Lists whose entries are told apart, so that a wrong position shows.
    private static (EffectiveThemeDeck Deck, FormatScheme Formats) Deck()
    {
        var deck = new EffectiveThemeDeck();
        FormatScheme formats = deck.Master.Theme.Formats;
        for (int i = 0; i < 3; i++)
        {
            var color = ColorSpec.FromSrgb(0, 0, (byte)i);
            formats.SetFillStyle(i, Fill.Solid(color));
            formats.SetBackgroundFillStyle(i, Fill.Solid(ColorSpec.FromSrgb(10, 0, (byte)i)));
            formats.SetLineStyle(i, new LineProperties(width: new Length(1000 + i)));
            formats.SetEffectStyle(i, new EffectStyle(new EffectList(Glow: new Glow(color, new Length(2000 + i))), null, null));
        }

        return (deck, formats);
    }
}
