// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Background style references resolve with the fill rule and the color of the reference (T08.04.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-145")]
public sealed class BackgroundStyleTests
{
    // Index, the list and position it selects (-1 for no fill), and whether PS0804 is due.
    [TestMethod]
    [DataRow(0, false, -1, false)]
    [DataRow(1, false, 0, false)]
    [DataRow(1001, true, 0, false)]
    [DataRow(1009, true, 2, true)]
    public void AReference_SelectsItsFill_AndBindsItsColor(int index, bool background, int position, bool reported)
    {
        var deck = new EffectiveThemeDeck();
        var reference = new BackgroundStyleReference(index, ColorSpec.FromSrgb(1, 2, 3));
        FormatScheme formats = deck.Master.Theme.Formats;
        for (int i = 0; i < 3; i++)
        {
            formats.SetFillStyle(i, Fill.Solid(ColorSpec.FromSrgb(10, 0, (byte)i)));
            formats.SetBackgroundFillStyle(i, Fill.Solid(ColorSpec.FromSrgb(20, 0, (byte)i)));
        }

        EffectiveTheme theme = deck.Slide.GetEffectiveTheme();
        Fill? fill = theme.GetBackgroundStyle(reference.Index, reference.Color);

        Fill? expected = position < 0 ? null : Fill.Solid(ColorSpec.FromSrgb(background ? (byte)20 : (byte)10, 0, (byte)position));
        Assert.AreEqual(expected, fill);
        Assert.AreEqual(
            theme.Resolve(ColorSpec.FromSrgb(1, 2, 3)),
            theme.WithPlaceholderColor(reference.Color).Resolve(ColorSpec.FromScheme(SchemeColor.PlaceholderColor)));
        Assert.AreEqual(reported, deck.Sink.Diagnostics.Any(static d => d.Code.Value == "PS0804"));
    }
}
