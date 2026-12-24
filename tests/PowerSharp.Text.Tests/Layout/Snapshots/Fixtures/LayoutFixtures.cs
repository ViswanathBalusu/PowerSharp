// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout.Snapshots.Fixtures;

/// <summary>
/// The inputs of the layout snapshots (T12.23.02, TR-LYT-005), by name. Their font has an em of 1000 units with simple advances, so that at 10 pt a Latin letter is 5 pt wide, a space 2.5 pt and an
/// ideograph 10 pt, and a snapshot can be checked by hand.
/// </summary>
internal static class LayoutFixtures
{
    private const string Han = "\u65E5\u672C\u8A9E\u7D44\u7248\u6587\u5B57\u884C";
    private const string Kana = "\u304B\u306A\u30AB\u30CA\u3041\u30FC";
    private const string Marks = "\u3001\u3002\u300C\u300D\uFF08\uFF09\uFF01";
    private const string Hebrew = "\u05D0\u05D1\u05D2\u05D3\u05D4\u05D5";
    private const string Arabic = "\u0627\u0628\u062A\u062B\u062C";
    private const string Thai = "\u0E01\u0E32\u0E23\u0E19";

    // Hyphens, spaces of other kinds, joiners and the marks of directions.
    private const string Controls = "\u00AD\u200B\u200E\u200F\u2060\u2066\u2067\u2069\u202A\u202B\u202C";

    internal static byte[] Latin { get; } = Font(
        "Latin",
        null,
        ("abcdefghijklmnopqrstuvwxyz", 500),
        ("ABCDEFGHIJKLMNOPQRSTUVWXYZ", 700),
        ("0123456789", 500),
        (".,:;!'()/-\u2026\u2022\u2013", 250),
        ("%?\"$", 600),
        (" \u00A0", 250),
        (Hebrew + Arabic + Thai, 400),
        (Han + Kana + Marks, 1000),
        (Controls, 0));

    internal static byte[] Second { get; } = Font("Second", null, ("abcdefghijklmnopqrstuvwxyz0123456789", 600), (" .,-", 300));

    /// <summary>Gets the fixtures in the order of their areas.</summary>
    internal static IReadOnlyDictionary<string, TextLayoutInput> All { get; } = Create();

    private static Dictionary<string, TextLayoutInput> Create()
    {
        var all = new Dictionary<string, TextLayoutInput>(StringComparer.Ordinal);
        AddLineBreaks(all);
        AddParagraphs(all);
        AddRuns(all);
        AddTabs(all);
        AddBullets(all);
        AddColumns(all);
        AddVertical(all);
        AddOverflow(all);
        AddAutofit(all);
        AddBidi(all);
        return all;
    }

    private static void AddLineBreaks(Dictionary<string, TextLayoutInput> all)
    {
        (string Name, string Text)[] texts =
        [
            ("words", "ab cde fghi jk lmnop"),
            ("spaces", "ab   cde    fg "),
            ("longWord", "ab cdefghijklmnopqrst uv"),
            ("hyphen", "ab-cd-ef ghi-jkl"),
            ("softHyphen", "abcd\u00ADefgh\u00ADijkl mn"),
            ("noBreakSpace", "ab\u00A0cd ef\u00A0gh"),
            ("zeroWidthSpace", "abcd\u200Befgh\u200Bij"),
            ("wordJoiner", "ab\u2060-\u2060cd ef"),
            ("numbers", "12.5% $30 1,000 (a/b)"),
            ("ideographs", "\u65E5\u672C\u8A9E\u7D44\u7248\u6587\u5B57"),
            ("kinsoku", "\u65E5\u672C\u8A9E\u3002\u300C\u7D44\u7248\u300D\u3001\u6587\u5B57"),
            ("smallKana", "\u304B\u306A\u30AB\u3041\u30FC\u30CA\u3041\uFF01"),
            ("mixed", "ab\u65E5\u672Ccd \u8A9Eef 12\u7D44"),
        ];
        foreach ((string name, string text) in texts)
        {
            foreach (float width in (ReadOnlySpan<float>)[12, 24, 33, 60])
            {
                all.Add($"break-{name}-{Number(width)}", Input(width, 200, NoInsets, Paragraph(null, (text, Style("Latin")))));
            }

            all.Add($"break-{name}-noWrap", Input(33, 200, NoInsets with { Wrap = false }, Paragraph(null, (text, Style("Latin")))));
        }

        foreach (bool eastAsian in new[] { false, true })
        {
            foreach (bool latin in new[] { false, true })
            {
                foreach (bool hanging in new[] { false, true })
                {
                    var style = new LayoutParagraphStyle { EastAsianLineBreak = eastAsian, LatinLineBreak = latin, HangingPunctuation = hanging };
                    all.Add($"breakRules-eastAsian{eastAsian}-latin{latin}-hanging{hanging}", Input(30, 200, NoInsets, Paragraph(style, ("\u65E5\u672C\u8A9E\u3002\u7D44abcdefgh\u3001\u6587", Style("Latin")))));
                }
            }
        }

        LayoutRunStyle run = Style("Latin");
        all.Add("break-lineBreaks", Input(40, 200, NoInsets, Paragraph(null, ("ab", run), ("\v", run), ("\v", run), ("cd ef gh", run), ("\v", run))));
        all.Add("break-emptyParagraphs", Input(40, 200, NoInsets, Paragraphs(null, string.Empty, "ab", string.Empty, "cd")));
        all.Add("break-object", Input(40, 200, NoInsets, new LayoutParagraph(
            new LayoutParagraphStyle(),
            [new LayoutInline.Text("ab ", run, 0, 3), new LayoutInline.Object(new InlineObjectMetrics(20, 14, 6), 5, run, 3), new LayoutInline.Text(" cd ef", run, 4, 6)],
            run,
            null,
            0)));
    }

    private static void AddParagraphs(Dictionary<string, TextLayoutInput> all)
    {
        const string Text = "ab cd ef gh ij kl";
        foreach (LayoutAlignment alignment in Enum.GetValues<LayoutAlignment>())
        {
            all.Add($"align-{alignment}", Input(38, 200, NoInsets, Paragraphs(new LayoutParagraphStyle { Alignment = alignment }, Text)));
            all.Add($"align-{alignment}-ideographs", Input(38, 200, NoInsets, Paragraphs(new LayoutParagraphStyle { Alignment = alignment }, "\u65E5\u672C\u8A9E\u7D44\u7248\u6587\u5B57")));
        }

        (string Name, LayoutParagraphStyle Style)[] styles =
        [
            ("margins", new() { MarginLeftPt = 10, MarginRightPt = 5 }),
            ("indent", new() { IndentPt = 12 }),
            ("hanging", new() { MarginLeftPt = 14, IndentPt = -14 }),
            ("lines80", new() { LineSpacing = new(false, 0.8f) }),
            ("lines150", new() { LineSpacing = new(false, 1.5f) }),
            ("lines18pt", new() { LineSpacing = new(true, 18) }),
            ("before", new() { SpaceBefore = new(true, 6) }),
            ("beforePercent", new() { SpaceBefore = new(false, 0.5f) }),
            ("after", new() { SpaceAfter = new(true, 6) }),
            ("both", new() { SpaceBefore = new(true, 4), SpaceAfter = new(false, 1) }),
        ];
        foreach ((string name, LayoutParagraphStyle style) in styles)
        {
            all.Add($"paragraph-{name}", Input(50, 200, NoInsets, Paragraphs(style, Text, "mn", "op qr")));
            all.Add($"paragraph-{name}-firstAndLast", Input(50, 200, NoInsets with { SpaceFirstLastParagraph = true, Anchor = LayoutAnchor.Center }, Paragraphs(style, Text, "mn")));
        }
    }

    private static void AddRuns(Dictionary<string, TextLayoutInput> all)
    {
        LayoutRunStyle run = Style("Latin");
        (string Name, LayoutRunStyle Style)[] styles =
        [
            ("large", run with { SizePt = 20 }),
            ("otherFont", Style("Second")),
            ("bold", run with { Bold = true }),
            ("italic", run with { Italic = true }),
            ("allCaps", run with { Caps = LayoutCaps.All }),
            ("smallCaps", run with { Caps = LayoutCaps.Small }),
            ("spacing", run with { SpacingPt = 2 }),
            ("condensed", run with { SpacingPt = -1 }),
            ("superscript", run with { BaselineShift = 0.3f }),
            ("subscript", run with { BaselineShift = -0.25f }),
            ("underline", run with { Underline = UnderlineStyle.Single }),
            ("wordUnderline", run with { Underline = UnderlineStyle.Words }),
            ("strike", run with { Strike = StrikeStyle.Double }),
            ("highlight", run with { HighlightKey = 4 }),
            ("normalized", run with { NormalizeHeight = true }),
        ];
        foreach ((string name, LayoutRunStyle style) in styles)
        {
            all.Add($"run-{name}", Input(45, 200, NoInsets, Paragraph(null, ("ab ", run), ("cd ef gh", style with { StyleKey = 1 }), (" ij", run))));
        }

        foreach (LayoutFontAlignment alignment in Enum.GetValues<LayoutFontAlignment>())
        {
            all.Add($"fontAlign-{alignment}", Input(100, 200, NoInsets, Paragraph(new LayoutParagraphStyle { FontAlignment = alignment }, ("ab", run), ("cd", run with { SizePt = 24, StyleKey = 1 }), ("\u65E5", run))));
        }
    }

    private static void AddTabs(Dictionary<string, TextLayoutInput> all)
    {
        (string Name, string Text)[] texts = [("one", "ab\tcd"), ("two", "a\t12.5\tefg"), ("leading", "\tab"), ("double", "a\t\tb"), ("wraps", "abcd\tefgh ij\tkl mn")];
        foreach (LayoutTabAlignment alignment in Enum.GetValues<LayoutTabAlignment>())
        {
            var style = new LayoutParagraphStyle { TabStops = [new LayoutTabStop(30, alignment), new LayoutTabStop(55, alignment)] };
            foreach ((string name, string text) in texts)
            {
                all.Add($"tab-{alignment}-{name}", Input(70, 200, NoInsets, Paragraphs(style, text)));
            }

            all.Add($"tab-{alignment}-rightToLeft", Input(70, 200, NoInsets, Paragraphs(style with { RightToLeft = true }, "\u05D0\u05D1\t\u05D2\t12.5")));
        }

        foreach ((string name, string text) in texts)
        {
            all.Add($"tab-default-{name}", Input(70, 200, NoInsets, Paragraphs(new LayoutParagraphStyle { DefaultTabSizePt = 20 }, text)));
            all.Add($"tab-hanging-{name}", Input(70, 200, NoInsets, Paragraphs(new LayoutParagraphStyle { DefaultTabSizePt = 20, MarginLeftPt = 25, IndentPt = -25 }, text)));
        }
    }

    private static void AddBullets(Dictionary<string, TextLayoutInput> all)
    {
        LayoutRunStyle style = Style("Latin") with { StyleKey = 9 };
        (string Name, LayoutBullet Bullet)[] bullets =
        [
            ("character", new() { Kind = LayoutBulletKind.Text, Text = "\u2022", LogicalText = "\u2022", Style = style }),
            ("number", new() { Kind = LayoutBulletKind.Text, Text = "12.", LogicalText = "12.", Style = style }),
            ("large", new() { Kind = LayoutBulletKind.Text, Text = "\u2022", LogicalText = "\u2022", Style = style with { SizePt = 18 } }),
            ("picture", new() { Kind = LayoutBulletKind.Picture, Style = style, PictureId = 2, PictureAspectRatio = 1.5f }),
        ];
        (string Name, LayoutParagraphStyle Style)[] paragraphs =
        [
            ("hanging", new() { MarginLeftPt = 14, IndentPt = -14 }),
            ("narrow", new() { MarginLeftPt = 4, IndentPt = -4 }),
            ("indented", new() { MarginLeftPt = 5, IndentPt = 8 }),
            ("centered", new() { MarginLeftPt = 14, IndentPt = -14, Alignment = LayoutAlignment.Center }),
            ("right", new() { MarginLeftPt = 14, IndentPt = -14, Alignment = LayoutAlignment.Right }),
            ("level2", new() { Level = 2, MarginLeftPt = 28, IndentPt = -14 }),
        ];
        foreach ((string name, LayoutBullet bullet) in bullets)
        {
            foreach ((string place, LayoutParagraphStyle paragraph) in paragraphs)
            {
                all.Add($"bullet-{name}-{place}", Input(60, 200, NoInsets, [.. Paragraphs(paragraph, "ab cd ef gh ij", "kl").Select(one => one with { Bullet = bullet })]));
            }

            all.Add($"bullet-{name}-rightToLeft", Input(60, 200, NoInsets, [.. Paragraphs(paragraphs[0].Style with { RightToLeft = true }, "\u05D0\u05D1 \u05D2\u05D3 \u05D4\u05D5 \u05D0\u05D1 \u05D2").Select(one => one with { Bullet = bullet })]));
        }
    }

    private static void AddColumns(Dictionary<string, TextLayoutInput> all)
    {
        foreach (int count in new[] { 2, 3, 4 })
        {
            foreach (float spacing in (ReadOnlySpan<float>)[0, 12])
            {
                foreach (float height in (ReadOnlySpan<float>)[24, 48, 200])
                {
                    TextBoxSettings box = NoInsets with { ColumnCount = count, ColumnSpacingPt = spacing };
                    all.Add($"columns-{count}-{Number(spacing)}-{Number(height)}", Input(150, height, box, Paragraphs(null, "ab cd ef gh ij kl mn op", "qr", "st uv wx yz ab cd")));
                }
            }

            all.Add($"columns-{count}-rightToLeft", Input(150, 24, NoInsets with { ColumnCount = count, ColumnSpacingPt = 6, RightToLeftColumns = true }, Paragraphs(null, "ab cd ef gh ij kl mn op", "qr", "st uv wx yz ab cd")));
        }

        foreach (LayoutAnchor anchor in Enum.GetValues<LayoutAnchor>())
        {
            all.Add($"columns-anchor-{anchor}", Input(100, 50, NoInsets with { ColumnCount = 2, ColumnSpacingPt = 10, Anchor = anchor }, Paragraphs(null, "ab cd ef gh ij kl mn op qr st uv wx")));
        }
    }

    private static void AddVertical(Dictionary<string, TextLayoutInput> all)
    {
        foreach (LayoutVerticalType type in Enum.GetValues<LayoutVerticalType>().Where(static type => type != LayoutVerticalType.Horizontal))
        {
            foreach ((string name, string text) in new[] { ("latin", "ab cd ef gh"), ("ideographs", "\u65E5\u672C\u8A9E\u3002\u7D44\u300C\u7248\u300D"), ("mixed", "ab\u65E5 12\u672C\u30FC") })
            {
                all.Add($"vertical-{type}-{name}", Input(80, 40, NoInsets with { VerticalType = type }, Paragraphs(null, text, "ij")));
            }

            foreach (LayoutAnchor anchor in new[] { LayoutAnchor.Center, LayoutAnchor.Bottom })
            {
                all.Add($"vertical-{type}-{anchor}", Input(80, 40, NoInsets with { VerticalType = type, Anchor = anchor, InsetLeftPt = 3, InsetTopPt = 5, InsetRightPt = 7, InsetBottomPt = 9 }, Paragraphs(null, "ab \u65E5\u672C")));
            }

            all.Add($"vertical-{type}-centered", Input(80, 40, NoInsets with { VerticalType = type }, Paragraphs(new LayoutParagraphStyle { Alignment = LayoutAlignment.Center }, "ab \u65E5\u672C")));
        }
    }

    private static void AddOverflow(Dictionary<string, TextLayoutInput> all)
    {
        foreach (LayoutVerticalOverflow vertical in Enum.GetValues<LayoutVerticalOverflow>())
        {
            foreach (LayoutHorizontalOverflow horizontal in Enum.GetValues<LayoutHorizontalOverflow>())
            {
                foreach (LayoutAnchor anchor in Enum.GetValues<LayoutAnchor>())
                {
                    TextBoxSettings box = NoInsets with { VerticalOverflow = vertical, HorizontalOverflow = horizontal, Anchor = anchor };
                    all.Add($"overflow-{vertical}-{horizontal}-{anchor}", Input(40, 30, box, Paragraphs(null, "ab cd ef gh ij kl mn op")));
                }

                all.Add($"overflow-{vertical}-{horizontal}-wide", Input(40, 30, NoInsets with { VerticalOverflow = vertical, HorizontalOverflow = horizontal, Wrap = false, AnchorCenter = true }, Paragraphs(null, "ab cd ef gh ij kl mn op")));
                all.Add($"overflow-{vertical}-{horizontal}-fits", Input(40, 30, NoInsets with { VerticalOverflow = vertical, HorizontalOverflow = horizontal }, Paragraphs(null, "ab cd ef")));
            }
        }
    }

    private static void AddAutofit(Dictionary<string, TextLayoutInput> all)
    {
        LayoutAutofit[] settings =
        [
            new(LayoutAutofitKind.Normal),
            new(LayoutAutofitKind.Normal, 0.8f, 0.1f),
            new(LayoutAutofitKind.Normal, 0.55f, 0.2f),
            new(LayoutAutofitKind.Normal, 0.9f, 0, IsStale: true),
            new(LayoutAutofitKind.Shape),
        ];
        (string Name, string[] Texts)[] texts = [("fits", ["ab cd"]), ("little", ["ab cd ef gh ij kl", "mn"]), ("much", ["ab cd ef gh ij kl mn op", "qr st uv", "wx yz ab cd ef"])];
        for (int i = 0; i < settings.Length; i++)
        {
            foreach ((string name, string[] paragraphs) in texts)
            {
                foreach (LayoutAnchor anchor in new[] { LayoutAnchor.Top, LayoutAnchor.Center })
                {
                    all.Add($"autofit-{i}{settings[i].Kind}-{name}-{anchor}", Input(50, 40, NoInsets with { Autofit = settings[i], Anchor = anchor }, Paragraphs(null, paragraphs)));
                }
            }
        }
    }

    private static void AddBidi(Dictionary<string, TextLayoutInput> all)
    {
        (string Name, string Text)[] texts =
        [
            ("hebrew", "\u05D0\u05D1\u05D2 \u05D3\u05D4 \u05D5\u05D0"),
            ("arabic", "\u0627\u0628 \u062A\u062B\u062C \u0627"),
            ("latinIn", "\u05D0\u05D1 ab cd \u05D2\u05D3"),
            ("numbersIn", "\u05D0\u05D1 12.5 \u05D2 30% \u05D3"),
            ("hebrewIn", "ab \u05D0\u05D1 \u05D2\u05D3 cd"),
            ("brackets", "a (\u05D0\u05D1) b \u05D2 (c)"),
            ("marks", "a\u200F! \u05D0\u200E! b"),
            ("isolates", "ab \u2067\u05D0 cd\u2069 ef"),
            ("embedding", "ab \u202Bcd \u05D0\u202C ef"),
        ];
        foreach ((string name, string text) in texts)
        {
            foreach (bool rightToLeft in new[] { false, true })
            {
                foreach (LayoutAlignment alignment in new[] { LayoutAlignment.Left, LayoutAlignment.Right, LayoutAlignment.Justify })
                {
                    all.Add($"bidi-{name}-{(rightToLeft ? "rtl" : "ltr")}-{alignment}", Input(30, 200, NoInsets, Paragraphs(new LayoutParagraphStyle { RightToLeft = rightToLeft, Alignment = alignment }, text)));
                }
            }
        }
    }

    private static TextLayoutInput Input(float width, float height, TextBoxSettings box, params LayoutParagraph[] paragraphs)
    {
        return new TextLayoutInput { TextRectangle = new SizeF(width, height), Box = box, Paragraphs = [.. paragraphs.Select(static (paragraph, index) => paragraph with { SourceIndex = index })] };
    }

    private static string Number(float value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
