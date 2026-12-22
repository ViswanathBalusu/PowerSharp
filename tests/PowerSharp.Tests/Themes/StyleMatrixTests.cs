// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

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
        IReadOnlyList<PreservedPayload> list = background ? formats.BackgroundFillStyles : formats.FillStyles;
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

        PreservedPayload? expected = position < 0 ? null : list[position];
        Assert.AreSame(expected, theme.GetFillStyle(index, null).Style);
        Assert.AreSame(expected, theme.GetBackgroundStyle(index, null).Style);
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

        Assert.AreSame(position < 0 ? null : formats.LineStyles[position], theme.GetLineStyle(index, null).Style);
        Assert.AreSame(position < 0 ? null : formats.EffectStyles[position], theme.GetEffectStyle(index, null).Style);
        Assert.AreEqual(reported, deck.Sink.Diagnostics.Any(static d => d.Code.Value == "PS0804"));
    }

    [TestMethod]
    public void TheEntry_ResolvesPhClr_AsTheColorOfTheReference()
    {
        (EffectiveThemeDeck deck, _) = Deck();
        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();
        var phClr = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);

        StyleMatrixEntry entry = theme.GetFillStyle(1, ColorSpec.FromScheme(SchemeColor.Accent1));

        Assert.AreEqual(theme.Resolve(EffectiveThemeDeck.MasterAccent), entry.Colors.Resolve(phClr));
        Assert.AreEqual(theme.Resolve(ColorSpec.FromSrgb(1, 2, 3)), theme.GetLineStyle(1, ColorSpec.FromSrgb(1, 2, 3)).Colors.Resolve(phClr));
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
            formats.SetFillStyle(i, Entry("solidFill", i));
            formats.SetBackgroundFillStyle(i, Entry("solidFill", 10 + i));
            formats.SetLineStyle(i, Entry("ln", i));
            formats.SetEffectStyle(i, Entry("effectStyle", i));
        }

        return (deck, formats);
    }

    private static PreservedPayload Entry(string name, int mark)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            A,
            name,
            "<a:" + name + " xmlns:a=\"" + A + "\" x=\"" + mark.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"/>",
            "a");
    }
}
