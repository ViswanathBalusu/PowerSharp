// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>Text transforms of the layout and their offsets (T12.05.08, FR-LYT-210). At 10 pt a letter is 5 pt wide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextTransformTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefghijABCDEFGHIJ~S\u00DF", 500), (" ", 250));

    [TestMethod]
    [Requirement("FR-LYT-210")]
    public void LongerText_IsLaidOut_AndHitTestsGiveModelOffsets()
    {
        // 10 letters become 14: a sign follows the letters at 2, 4, 7 and 9.
        TextLayout layout = Layout("abcdefghij", new Longer(), 200);

        Assert.AreEqual("abc~de~fgh~ij~", layout.GlyphRuns.Single().Run.SourceText);
        Assert.AreEqual(70f, layout.Lines[0].Bounds.Width, 1e-3f);
        Assert.AreEqual((0, 10), (layout.Lines[0].Start, layout.Lines[0].Length));

        // Letter for letter: which character of the model stands at the middle of each cell of 5 pt.
        int[] expected = [0, 1, 2, 2, 3, 4, 4, 5, 6, 7, 7, 8, 9, 9];
        CollectionAssert.AreEqual(expected, Enumerable.Range(0, 14).Select(i => layout.HitTest(new PointF((i * 5) + 2, 5)).Start).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    public void RangeRectangles_CoverWhatACharacterBecame()
    {
        TextLayout layout = Layout("abcdefghij", new Longer(), 200);

        RectangleF c = layout.GetRangeRectangles(0, 2, 1).Single();
        RectangleF d = layout.GetRangeRectangles(0, 3, 1).Single();

        Assert.AreEqual((10f, 10f), (c.X, c.Width));
        Assert.AreEqual((20f, 5f), (d.X, d.Width));
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    public void LongerText_NeedsMoreLines_WhichKeepTheirModelRanges()
    {
        TextLayout plain = Layout("abcd abcd", null, 48);
        TextLayout longer = Layout("abcd abcd", new Longer(), 48);

        Assert.HasCount(1, plain.Lines);
        Assert.HasCount(2, longer.Lines);
        Assert.AreEqual((0, 5), (longer.Lines[0].Start, longer.Lines[0].Length));
        Assert.AreEqual((5, 4), (longer.Lines[1].Start, longer.Lines[1].Length));
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    [Requirement("FR-LYT-192")]
    public void Capitals_FollowTheTransform()
    {
        // "aßb" becomes "aßb~" and then "ASSB~".
        TextLayout layout = Layout("a\u00DFb", new Longer(), 200, LayoutCaps.All);

        Assert.AreEqual("ASSB~", layout.GlyphRuns.Single().Run.SourceText);
        CollectionAssert.AreEqual(new List<int> { 0, 1, 1, 2, 2 }, Enumerable.Range(0, 5).Select(i => layout.HitTest(new PointF((i * 5) + 2, 5)).Start).ToList());
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    [Requirement("FR-LYT-293")]
    public void SmallCapitals_KeepTheTransformedLetters()
    {
        // "aab" becomes "aab~"; its small capitals are drawn as "AAB~".
        TextLayout layout = Layout("aab", new Longer(), 200, LayoutCaps.Small);

        Assert.AreEqual("aab~", string.Concat(layout.GlyphRuns.Select(static run => run.Run.SourceText)));
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    public void TextCanBecomeEmpty()
    {
        TextLayout layout = Layout("abc", new Fixed(new TransformedText(string.Empty, [])), 200);

        Assert.IsEmpty(layout.GlyphRuns);
        Assert.HasCount(1, layout.Lines);
        Assert.AreEqual(12f, layout.Lines[0].Bounds.Height, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    public void OffsetsBehindTheText_AreThoseOfItsLastCharacter()
    {
        TextLayout layout = Layout("a", new Fixed(new TransformedText("abc", [0, 5, 900])), 200);

        Assert.AreEqual((0, 1), (layout.Lines[0].Start, layout.Lines[0].Length));
        Assert.AreEqual(0, layout.HitTest(new PointF(12, 5)).Start);
    }

    [TestMethod]
    [Requirement("FR-LYT-210")]
    public void WrongOffsets_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new TransformedText("ab", [0]));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new TransformedText("ab", [1, 0]));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new TransformedText("ab", [-1, 0]));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new TransformedText(null!, []));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new TransformedText("ab", null!));
    }

    private static TextLayout Layout(string text, ITextTransform? transform, float width, LayoutCaps caps = LayoutCaps.None)
    {
        using FontProvider provider = Provider(s_font);
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(width, 500),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = [Paragraph(null, (text, Style("Latin") with { Caps = caps }))],
            Transform = transform,
        };
        return TextLayoutEngine.Layout(input, provider);
    }

    /// <summary>A pseudo-localization that makes text 1.4 times as long.</summary>
    private sealed class Longer : ITextTransform
    {
        public TransformedText Transform(string text, string language)
        {
            var result = new StringBuilder();
            var offsets = new List<int>();
            for (int i = 0; i < text.Length; i++)
            {
                _ = result.Append(text[i]);
                offsets.Add(i);
                if (text[i] != ' ' && result.Length < (int)((i + 1) * 1.4))
                {
                    _ = result.Append('~');
                    offsets.Add(i);
                }
            }

            return new TransformedText(result.ToString(), offsets);
        }
    }

    private sealed class Fixed(TransformedText result) : ITextTransform
    {
        public TransformedText Transform(string text, string language)
        {
            return result;
        }
    }
}
