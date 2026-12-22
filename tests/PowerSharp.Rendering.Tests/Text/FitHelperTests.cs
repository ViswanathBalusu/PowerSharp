// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>The largest size and the capacity of a body (T12.10.05). A character is half as wide as the font size and a line 1.2 times as high.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FitHelperTests
{
    [TestMethod]
    [Requirement("FR-LYT-267")]
    [DataRow("a", 200.0, 24.0, 20.0)] // The height decides: 24 / 1.2.
    [DataRow("a", 200.0, 23.9, 19.5)]
    [DataRow("a\nb\nc", 200.0, 72.0, 20.0)]
    [DataRow("aaaa aaaa", 60.0, 48.0, 20.0)] // Four characters and a break on each line.
    [DataRow("a", 200.0, 1000.0, 400.0)] // The largest size of the options.
    [DataRow("a", 200.0, 1.0, 0.0)]
    public void FindMaxFontSize_IsTheLastHalfPointThatFits(string text, double width, double height, double expected)
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox(text, width, height, new Autofit.Normal(Ratio.FromPercent(40)));
        long version = deck.Presentation.Version;

        Assert.AreEqual(Length.FromPoints(expected), body.FindMaxFontSize(new FitOptions { Fonts = deck.Fonts }));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-267")]
    public void FindMaxFontSize_StaysInTheRange()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a");
        var options = new FitOptions { Fonts = deck.Fonts, MinFontSize = Length.FromPoints(10.2), MaxFontSize = Length.FromPoints(12.4) };

        Assert.AreEqual(Length.FromPoints(12), body.FindMaxFontSize(options));
        Assert.AreEqual(Length.Zero, body.FindMaxFontSize(options with { MinFontSize = Length.FromPoints(30), MaxFontSize = Length.FromPoints(40) }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FitOptions { MinFontSize = Length.Zero });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FitOptions { MaxFontSize = Length.FromPoints(4001) });
    }

    [TestMethod]
    [Requirement("FR-LYT-267")]
    [DataRow("aaaa", 60.0, 48.0, 11, 2)] // "aaaa ", then "aaaa a": the last word may be cut.
    [DataRow("aaaa", 60.0, 47.0, 6, 1)]
    [DataRow("a b\tc\r\nd", 100.0, 24.0, 10, 1)]
    [DataRow("aaaa", 60.0, 20.0, 0, 0)]
    public void EstimateCapacity_FillsTheArea(string sample, double width, double height, int characters, int lines)
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("some text that does not count", width, height);

        Assert.AreEqual(new TextCapacity(characters, lines), body.EstimateCapacity(sample, new MeasureOptions { Fonts = deck.Fonts }));
    }

    [TestMethod]
    [Requirement("FR-LYT-267")]
    public void EstimateCapacity_UsesTheEffectiveSize()
    {
        using var deck = new FitTestDeck();
        var options = new MeasureOptions { Fonts = deck.Fonts };
        TextBody body = deck.AddTextBox("x", 60, 48, new Autofit.Normal(Ratio.FromPercent(50)));

        // At 10 pt a line of 60 pt has two words of four characters, and four lines of 12 pt fit. The last one also has the start of a word.
        Assert.AreEqual(new TextCapacity(42, 4), body.EstimateCapacity("aaaa", options));

        // Large areas need more text than the first try.
        TextCapacity large = deck.AddTextBox("x", 1000, 2400).EstimateCapacity("aaaa", options);
        Assert.AreEqual(100, large.Lines);
        Assert.AreEqual(10000, large.Characters);
    }

    [TestMethod]
    [Requirement("FR-LYT-267")]
    public void BodiesWithoutAnArea_AreRejected()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("x", 0, 0);

        Assert.ThrowsExactly<InvalidOperationException>(() => body.FindMaxFontSize());
        Assert.ThrowsExactly<InvalidOperationException>(() => body.EstimateCapacity("a"));
        Assert.ThrowsExactly<ArgumentException>(() => body.EstimateCapacity(" "));
        Assert.ThrowsExactly<ArgumentNullException>(() => body.EstimateCapacity(null!));
        Assert.ThrowsExactly<OperationCanceledException>(() => body.FindMaxFontSize(null, new CancellationToken(canceled: true)));
    }
}
