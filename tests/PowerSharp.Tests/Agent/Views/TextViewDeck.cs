// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>
/// The deck that the tests of the text fields share. Slide 256 has <c>Content</c> (shape 2): math, numbers from 3 with a level below, a link, and a slide number field
/// whose stored text is out of date. Slide 257 has <c>Style</c> (shape 2): a paragraph of three formats and one with Japanese text, in a body with its own format,
/// autofit and list style.
/// </summary>
internal static class TextViewDeck
{
    internal static Presentation New()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("11111111-2222-3333-4444-555555555555"), TimeProvider = new FixedTime() });
        TextBody content = AddBox(presentation, "Content", "Revenue grew ");
        Paragraph first = content.Paragraphs[0];
        first.InsertItem(first.Items.Count, MathItem.FromLatex("E=mc^2"));
        _ = first.AppendRun(" fast");
        Paragraph number = content.AddParagraph("Plan");
        number.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
        Paragraph below = content.AddParagraph("See the ");
        below.Level = 1;
        below.Properties.Bullet = new Bullet.Character("-");
        below.AppendRun("report").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/report");
        Paragraph next = content.AddParagraph("Page ");
        next.Level = 0;
        next.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
        next.AppendField(FieldType.SlideNumber).CachedText = "9";

        TextBody style = AddBox(presentation, "Style", "Mostly plain ");
        Paragraph mixed = style.Paragraphs[0];
        var plain = (Run)mixed.Items[0];
        plain.Properties.Latin = new TextFont("Contoso Sans");
        plain.Properties.Size = Length.FromPoints(24);
        plain.Properties.Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 0));
        plain.Properties.Language = "en-US";
        Run bold = mixed.AppendRun("bold", plain.Properties.Clone());
        bold.Properties.Bold = true;
        Run red = mixed.AppendRun(" red", plain.Properties.Clone());
        red.Properties.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
        red.Properties.Highlight = ColorSpec.FromSrgb(255, 255, 0);
        red.Properties.Strike = TextStrike.Single;
        red.Properties.Spacing = Length.FromPoints(1.5);
        mixed.Properties.Alignment = TextAlignment.Justify;
        mixed.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
        mixed.Properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(6));
        mixed.Properties.MarginLeft = Length.FromPoints(27);
        mixed.Properties.Indent = Length.FromPoints(-13.5);
        mixed.Properties.Bullet = new Bullet.Character("\u2022");
        mixed.Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
        mixed.Properties.BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(0, 128, 0));
        mixed.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Contoso Symbols"));
        Paragraph japanese = style.AddParagraph();
        Run tokyo = japanese.AppendRun("\u6771\u4eac", plain.Properties.Clone());
        tokyo.Properties.EastAsian = new TextFont("Contoso Mincho");
        tokyo.Properties.Language = "ja-JP";
        style.Properties.InsetLeft = Length.FromPoints(7.2);
        style.Properties.InsetTop = Length.FromPoints(0);
        style.Properties.InsetRight = Length.FromPoints(10);
        style.Properties.InsetBottom = Length.FromPoints(3.6);
        style.Properties.Anchor = TextAnchor.Bottom;
        style.Properties.AnchorCenter = true;
        style.Properties.VerticalType = VerticalTextKind.Vertical270;
        style.Properties.ColumnCount = 2;
        style.Properties.ColumnSpacing = Length.FromPoints(18);
        style.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(92.5), Ratio.FromPercent(10));
        style.ListStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Left;
        style.ListStyle.GetOrCreateLevel(2).Alignment = TextAlignment.Left;
        return presentation;
    }

    /// <summary>Returns the JSON of the paragraphs or, without an index, of the whole text of the shape 2 of a slide.</summary>
    internal static string Json(Presentation presentation, DetailLevel detail, uint slide, int? paragraph = null)
    {
        string text = FormattableString.Invariant($"slide:{slide}/shape:2/text");
        string json = presentation.Describe(new DescribeOptions(detail, [ElementRef.Parse(FormattableString.Invariant($"slide:{slide}/shape:2"))])).Deck.ToString();
        string start = "{\"ref\":\"" + text + (paragraph is { } index ? FormattableString.Invariant($"/para:{index}\"") : "\"");
        int from = json.IndexOf(start, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, from, json);
        int depth = 0;
        int to = Enumerable.Range(from, json.Length - from).First(i => (depth += json[i] switch { '{' => 1, '}' => -1, _ => 0 }) == 0);
        return json[from..(to + 1)];
    }

    private static TextBody AddBox(Presentation presentation, string name, string text)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(914400), new Length(914400), new Length(5486400), new Length(1828800)), text);
        shape.Name = name;
        return shape.TextBody!;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 3, 5, 9, 30, 0, TimeSpan.Zero);
        }
    }
}
