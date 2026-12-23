// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Tests.Imaging;

/// <summary>Tests of the comparison of text word by word, on words made of bars (FR-TST-141).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-141")]
public sealed class TextInkTests
{
    private static readonly TextInkLimits s_limits = new() { Offset = 0.5, Spread = 0.05, Amount = 0.1, Color = 0.05, Shape = 0.9 };

    [TestMethod]
    public void EqualPictures_HaveEqualWords()
    {
        IReadOnlyList<TextInkWord> words = TextInk.Compare(Draw(), null, Draw(), null);

        Assert.HasCount(2, words);
        Assert.IsTrue(words.All(static word => word.IsWithin(s_limits)));
        TextInkWord median = TextInk.Median(words);
        Assert.AreEqual((0d, 0d, 1d, 1d, 1d), (median.OffsetX, median.OffsetY, median.SpreadX, median.SpreadY, median.Amount));
        Assert.AreEqual(1, median.Shape, 1e-9);
    }

    [TestMethod]
    [DataRow("right", DisplayName = "a pixel to the right")]
    [DataRow("down", DisplayName = "a pixel down")]
    [DataRow("wide", DisplayName = "wider")]
    [DataRow("heavy", DisplayName = "heavier strokes")]
    [DataRow("color", DisplayName = "another color")]
    [DataRow("missing", DisplayName = "a missing word")]
    public void AFault_LeavesTheLimits(string fault)
    {
        RgbaImage actual = fault switch
        {
            "right" => Draw(x: 1),
            "down" => Draw(y: 1),
            "wide" => Draw(pitch: 5),
            "heavy" => Draw(stroke: 3),
            "color" => Draw(color: (200, 0, 0)),
            _ => Draw(count: 1),
        };

        Assert.Contains(static word => !word.IsWithin(s_limits), TextInk.Compare(Draw(), null, actual, null));
    }

    [TestMethod]
    public void TheBackground_DropsOut()
    {
        RgbaImage white = Draw(count: 0);
        RgbaImage yellow = Draw(count: 0, paper: (255, 255, 0));

        // Black on yellow changes no blue: the color of the ink is that of the change, so only the same paper gives the same words.
        IReadOnlyList<TextInkWord> words = TextInk.Compare(Draw(paper: (255, 255, 0)), yellow, Draw(paper: (255, 255, 0)), yellow);

        Assert.HasCount(2, words);
        Assert.IsEmpty(TextInk.Compare(yellow, yellow, white, white));
    }

    [TestMethod]
    public void ExpectedValues_MoveTheLimits()
    {
        var word = new TextInkWord(0, 0, 10, 10, -0.7, 0, 0.97, 0.97, 1, 0, 1);
        TextInkLimits moved = s_limits with { ExpectedOffset = (-0.7, 0), Offset = 0.2, ExpectedSpread = 0.97, Spread = 0.02 };

        Assert.IsFalse(word.IsWithin(s_limits));
        Assert.IsTrue(word.IsWithin(moved));
        Assert.IsFalse((word with { OffsetX = 0.3 }).IsWithin(moved));
        Assert.IsFalse((word with { SpreadX = 1 }).IsWithin(moved));
        Assert.IsFalse((word with { Shape = double.NaN }).IsWithin(moved));
    }

    [TestMethod]
    public void Median_OfNoWords_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => _ = TextInk.Median([]));
    }

    // Two words of four bars each.
    private static RgbaImage Draw(int count = 2, int x = 0, int y = 0, int pitch = 4, int stroke = 2, (byte R, byte G, byte B) color = default, (byte R, byte G, byte B)? paper = null)
    {
        (byte r, byte g, byte b) = paper ?? (255, 255, 255);
        var image = new RgbaImage(100, 30);
        for (int i = 0; i < image.Width * image.Height; i++)
        {
            image[i % image.Width, i / image.Width] = (r, g, b, 255);
        }

        for (int bar = 0; bar < 4 * count; bar++)
        {
            int left = 10 + x + (40 * (bar / 4)) + (pitch * (bar % 4));
            for (int i = 0; i < stroke * 12; i++)
            {
                image[left + (i % stroke), 8 + y + (i / stroke)] = (color.R, color.G, color.B, 255);
            }
        }

        return image;
    }
}
