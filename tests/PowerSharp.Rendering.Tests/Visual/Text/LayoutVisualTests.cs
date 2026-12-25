// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Text;

/// <summary>Vertical text, the styles of underlines, bullets and numbers, columns and overflow (T12.23.03), a page for each.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-LYT-008")]
public sealed class LayoutVisualTests
{
    internal static readonly VisualFixture Fixture = new("layout-features", "Text", CreateDeck, 0.95);

    private const string Words = "The quick brown fox jumps over the lazy dog while seven wizards pack my box with five dozen jugs of water.";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1, DisplayName = "vertical text")]
    [DataRow(2, DisplayName = "underlines")]
    [DataRow(3, DisplayName = "bullets and numbers")]
    [DataRow(4, DisplayName = "columns")]
    [DataRow(5, DisplayName = "overflow")]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Pages_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Vertical(AddSlide(deck));
        Underlines(AddSlide(deck));
        Lists(AddSlide(deck));
        Columns(AddSlide(deck));
        Overflow(AddSlide(deck));
        return deck;
    }

    private static void Vertical(Slide slide)
    {
        VerticalTextKind[] kinds = [.. Enum.GetValues<VerticalTextKind>().Where(static kind => kind != VerticalTextKind.Unknown)];
        for (int i = 0; i < kinds.Length; i++)
        {
            double x = 24 + (i * 132);
            AddLabel(slide, x, 14, 124, kinds[i].ToString());
            bool isStacked = kinds[i] is VerticalTextKind.WordArtVertical or VerticalTextKind.WordArtVerticalRtl;
            AddText(slide, "latin", x, 34, 118, 230, isStacked ? "Stack\nof two" : "First line\nThe second line is longer than the box is high", 15).TextBody!.Properties.VerticalType = kinds[i];
            AddText(slide, "mixed", x, 280, 118, 230, isStacked ? "東京A1\n中文" : "東京は2026年、(縦書き)のABC「テスト」です。", 16).TextBody!.Properties.VerticalType = kinds[i];
        }
    }

    private static void Underlines(Slide slide)
    {
        TextUnderline[] styles = [.. Enum.GetValues<TextUnderline>().Where(static style => style is not (TextUnderline.None or TextUnderline.Unknown))];
        for (int i = 0; i < styles.Length; i++)
        {
            double x = 30 + (i % 2 * 460);
            AutoShape line = AddText(slide, styles[i].ToString(), x, 14 + (i / 2 * 52), 440, 44, styles[i] + ": two words, gap", 24, frame: false);
            line.TextBody!.Paragraphs[0].Runs.First().Properties.Underline = styles[i];
        }

        TextStrike[] strikes = [TextStrike.Single, TextStrike.Double];
        for (int i = 0; i < strikes.Length; i++)
        {
            AddText(slide, "strike", 30 + (i * 460), 482, 440, 44, strikes[i] + " strike", 24, frame: false).TextBody!.Paragraphs[0].Runs.First().Properties.Strike = strikes[i];
        }
    }

    private static void Lists(Slide slide)
    {
        AutoShape bullets = AddText(slide, "bullets", 20, 20, 300, 500, "A disc\nA dash that is long enough for a second line below its text\nHalf as large, red\nTwice as large\nA level below\nAnother one below\nBack at the top\nNo bullet here", 16);
        Bullet[] marks = [new Bullet.Character("•"), new Bullet.Character("–"), new Bullet.Character("•"), new Bullet.Character("•"), new Bullet.Character("◦"), new Bullet.Character("▪"), new Bullet.Character("•"), new Bullet.None()];
        int[] levels = [0, 0, 0, 0, 1, 2, 0, 0];
        for (int i = 0; i < marks.Length; i++)
        {
            Indent(bullets.TextBody!.Paragraphs[i].Properties, marks[i], levels[i]);
        }

        bullets.TextBody!.Paragraphs[2].Properties.BulletColor = new BulletColor.Explicit(Rgb(0xD0, 0x20, 0x20));
        bullets.TextBody.Paragraphs[2].Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(50));
        bullets.TextBody.Paragraphs[3].Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(200));

        AutoShape numbers = AddText(slide, "numbers", 340, 20, 280, 500, "Starts at three\nFour\nA letter below\nThe next letter\nA roman number\nThe next one\nThe third one\nFive\nWith text that needs another line in this box", 16);
        (AutoNumberScheme Scheme, int Level)[] schemes =
        [
            (AutoNumberScheme.ArabicPeriod, 0), (AutoNumberScheme.ArabicPeriod, 0), (AutoNumberScheme.AlphaLcParenR, 1), (AutoNumberScheme.AlphaLcParenR, 1), (AutoNumberScheme.RomanLcPeriod, 2),
            (AutoNumberScheme.RomanLcPeriod, 2), (AutoNumberScheme.RomanLcPeriod, 2), (AutoNumberScheme.ArabicPeriod, 0), (AutoNumberScheme.ArabicPeriod, 0),
        ];
        for (int i = 0; i < schemes.Length; i++)
        {
            Indent(numbers.TextBody!.Paragraphs[i].Properties, new Bullet.AutoNumber(schemes[i].Scheme, schemes[i].Level == 0 ? 3 : 1), schemes[i].Level);
        }

        // One paragraph of each kind of number, without those of scripts that are shaped.
        AutoNumberScheme[] kinds = [.. Enum.GetValues<AutoNumberScheme>().Where(static scheme => scheme < AutoNumberScheme.Arabic1Minus)];
        AutoShape every = AddText(slide, "kinds", 640, 20, 300, 500, string.Join('\n', kinds), 11);
        for (int i = 0; i < kinds.Length; i++)
        {
            Indent(every.TextBody!.Paragraphs[i].Properties, new Bullet.AutoNumber(kinds[i], 2), 0);
        }
    }

    private static void Columns(Slide slide)
    {
        string text = string.Join('\n', Enumerable.Repeat(Words, 3));
        (int Count, double Gap, bool RightToLeft)[] boxes = [(1, 0, false), (2, 18, false), (3, 12, false), (2, 36, true)];
        for (int i = 0; i < boxes.Length; i++)
        {
            double x = 20 + (i % 2 * 470);
            double y = 34 + (i / 2 * 262);
            AddLabel(slide, x, y - 18, 400, $"{boxes[i].Count} columns, {boxes[i].Gap} pt apart{(boxes[i].RightToLeft ? ", the first one at the right" : string.Empty)}");
            TextBodyProperties body = AddText(slide, "columns", x, y, 450, 220, text, 13).TextBody!.Properties;
            body.ColumnCount = boxes[i].Count;
            body.ColumnSpacing = Length.FromPoints(boxes[i].Gap);
            body.RightToLeftColumns = boxes[i].RightToLeft;
        }
    }

    private static void Overflow(Slide slide)
    {
        TextVerticalOverflow[] modes = [TextVerticalOverflow.Overflow, TextVerticalOverflow.Clip, TextVerticalOverflow.Ellipsis];
        TextAnchor[] anchors = [TextAnchor.Top, TextAnchor.Center, TextAnchor.Bottom];
        for (int row = 0; row < modes.Length; row++)
        {
            for (int column = 0; column < anchors.Length; column++)
            {
                double x = 24 + (column * 180);
                double y = 60 + (row * 165);
                AddLabel(slide, x, y - 48, 160, $"{modes[row]}, {anchors[column]}");
                TextBodyProperties body = AddText(slide, "vertical overflow", x, y, 150, 62, Words, 13).TextBody!.Properties;
                body.VerticalOverflow = modes[row];
                body.Anchor = anchors[column];
            }
        }

        TextHorizontalOverflow[] across = [TextHorizontalOverflow.Overflow, TextHorizontalOverflow.Clip];
        for (int i = 0; i < across.Length; i++)
        {
            AddLabel(slide, 640, 12 + (i * 90), 250, $"{across[i]} across, no wrap");
            TextBodyProperties body = AddText(slide, "horizontal overflow", 640, 30 + (i * 90), 200, 40, "One line that is wider than its box is", 15).TextBody!.Properties;
            body.HorizontalOverflow = across[i];
            body.Wrap = TextWrapping.None;
        }

        AddLabel(slide, 640, 200, 250, "Shrunk to 62.5%, 20% less line spacing");
        AddText(slide, "shrunk", 640, 218, 200, 100, Words, 20).TextBody!.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(62.5), Ratio.FromPercent(20));
        AddLabel(slide, 640, 345, 250, "A word that is wider than the box");
        _ = AddText(slide, "long word", 640, 363, 120, 100, "Incomprehensibilities, extraordinarily", 20);
    }

    private static void Indent(ParagraphProperties properties, Bullet bullet, int level)
    {
        properties.Level = level;
        properties.MarginLeft = Length.FromPoints(24 * (level + 1));
        properties.Indent = Length.FromPoints(-24);
        properties.Bullet = bullet;
    }
}
