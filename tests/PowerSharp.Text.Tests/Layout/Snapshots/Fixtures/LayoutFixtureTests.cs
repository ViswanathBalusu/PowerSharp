// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout.Snapshots.Fixtures;

/// <summary>Compares the layouts of <see cref="LayoutFixtures"/> with committed snapshots (T12.23.02), and checks what holds for all of them without a snapshot.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LYT-005")]
public sealed class LayoutFixtureTests
{
    // A rounding error of positions in points.
    private const float Tolerance = 0.01f;

    public static IEnumerable<string> Names()
    {
        return LayoutFixtures.All.Keys;
    }

    [TestMethod]
    public void ThereAreAtLeast300Fixtures()
    {
        Assert.IsGreaterThanOrEqualTo(300, LayoutFixtures.All.Count);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Fixture_MatchesItsSnapshot(string name)
    {
        LayoutSnapshotHarness.Match(LayOut(name), name);
    }

    /// <summary>The lines of a paragraph follow each other without gaps and hold all of its text; what is hidden is counted.</summary>
    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Lines_HoldAllText(string name)
    {
        TextLayout layout = LayOut(name);
        TextLayoutInput input = LayoutFixtures.All[name];

        for (int i = 0; i < input.Paragraphs.Count; i++)
        {
            LayoutLine[] lines = [.. layout.Lines.Where(line => line.ParagraphIndex == i)];
            int length = input.Paragraphs[i].Inlines.Sum(static inline => inline.SourceLength);
            int end = 0;
            foreach (LayoutLine line in lines)
            {
                Assert.AreEqual(end, line.Start, $"paragraph {i}");
                end += line.Length;
            }

            if (layout.Overflow.HiddenLineCount == 0)
            {
                Assert.AreEqual(length, end, $"paragraph {i}");
            }
        }
    }

    /// <summary>Wrapped lines are no wider than their column but for a punctuation mark that hangs behind the margin.</summary>
    [TestMethod]
    public void WrappedLines_StayInTheirWidth()
    {
        foreach ((string name, TextLayoutInput input) in LayoutFixtures.All.Where(static fixture => fixture.Key.StartsWith("break-", StringComparison.Ordinal) && fixture.Value.Box.Wrap && fixture.Value.TextRectangle.Width >= 24))
        {
            foreach (LayoutLine line in LayOut(name).Lines)
            {
                string text = string.Concat(input.Paragraphs[line.ParagraphIndex].Inlines.OfType<LayoutInline.Text>().Select(static inline => inline.Value));
                bool hangs = text.Length >= line.Start + line.Length && line.Length > 0 && text[line.Start + line.Length - 1] is '\u3001' or '\u3002' or '\uFF01';
                Assert.IsLessThanOrEqualTo(input.TextRectangle.Width + (hangs ? 10 : 0) + Tolerance, line.Bounds.Width, name);
            }
        }
    }

    private static TextLayout LayOut(string name)
    {
        using FontProvider provider = Provider(LayoutFixtures.Latin, LayoutFixtures.Second);
        return TextLayoutEngine.Layout(LayoutFixtures.All[name], provider);
    }
}
