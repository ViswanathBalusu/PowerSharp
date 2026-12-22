// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>A comment, a reply or the last line of a comments area.</summary>
/// <param name="Number">The number of the badge before it, or <see langword="null"/> for none.</param>
/// <param name="Left">The left edge of the text on the page.</param>
/// <param name="Top">The top of the text on the page.</param>
/// <param name="Text">The text.</param>
/// <param name="LineCount">The number of lines that are shown.</param>
internal sealed record CommentBlock(int? Number, float Left, float Top, TextLayout Text, int LineCount);

/// <summary>Places the comments of a slide in the area next to it (FR-SCN-300, FR-SCN-303, spec 24 section 6.13).</summary>
/// <param name="Bounds">The area on the page.</param>
/// <param name="Blocks">What the area shows, from top to bottom.</param>
/// <param name="HiddenCount">The number of comments and replies that are not shown completely; the last block tells it when it is not 0.</param>
internal sealed record CommentsAreaLayout(RectangleF Bounds, IReadOnlyList<CommentBlock> Blocks, int HiddenCount)
{
    internal const float Padding = 8f;
    internal const float BadgeSize = 12f;

    private const float DefaultWidth = 180f;
    private const float DefaultHeightShare = 0.3f;
    internal const float BadgeGap = 4f;
    internal const float ReplyIndent = 12f;
    internal const float EntryGap = 6f;

    // "1/15/2024 10:30 AM" in English: the date and the time without seconds.
    private const int DateAndTime = 8;

    /// <summary>Gets the comments area of a page and its options, or <see langword="null"/> when the page has none.</summary>
    internal static (CommentsPlacement Placement, CommentsAreaOptions Options)? Find(SessionSnapshot snapshot, PageRef page)
    {
        return (page.Kind, snapshot.Options.PageLayout) switch
        {
            (ScenePageKind.Slide, SlidePageLayout { Comments: not CommentsPlacement.None } layout) => (layout.Comments, layout.CommentsArea),
            (ScenePageKind.NotesPage, NotesPageLayout { Comments: not CommentsPlacement.None } layout) when page.SubPage == 0 => (layout.Comments, layout.CommentsArea),
            _ => null,
        };
    }

    /// <summary>Gets where the area of a slide of a size is.</summary>
    internal static RectangleF GetBounds(SizeF slide, CommentsPlacement placement, CommentsAreaOptions options)
    {
        float? extent = options.Width is { } width ? (float)width.ToPoints() : null;
        return placement == CommentsPlacement.Right
            ? new RectangleF(slide.Width, 0, extent ?? DefaultWidth, slide.Height)
            : new RectangleF(0, slide.Height, slide.Width, extent ?? (DefaultHeightShare * slide.Height));
    }

    /// <summary>
    /// Places the comments one below the other. The first one that does not fit and all after it are left out, and a last line tells how many
    /// they are; when that is the very first, its lines that fit are shown.
    /// </summary>
    internal static CommentsAreaLayout Create(PageBuildState page, RectangleF bounds, IReadOnlyList<CommentEntry> entries)
    {
        var styles = CommentTextStyles.Create(page);
        float left = bounds.X + Padding + BadgeSize + BadgeGap;
        float right = bounds.Right - Padding;
        float bottom = bounds.Bottom - Padding;
        (Comment Comment, int? Number)[] comments =
        [
            .. entries.SelectMany(static entry => entry.Replies.Select(static reply => (reply, (int?)null)).Prepend((entry.Comment, entry.Number))),
        ];
        var blocks = new List<CommentBlock>();
        float moreHeight = HeightOf(LayoutMore(1));
        float top = bounds.Y + Padding;
        int shown = 0;
        for (; shown < comments.Length; shown++)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            (Comment comment, int? number) = comments[shown];
            float x = number is null ? left + ReplyIndent : left;
            TextLayout text = page.Request.Caches.TextLayouts.GetOrLayout(
                Describe(comment, page.Options, styles, right - x), page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);
            float height = HeightOf(text);

            // Unless it is the last one, the line about the others has to fit below it.
            float limit = shown == comments.Length - 1 ? bottom : bottom - moreHeight - EntryGap;
            if (top + Math.Max(height, number is null ? 0 : BadgeSize) <= limit)
            {
                blocks.Add(new CommentBlock(number, x, top, text, text.Lines.Count));
                top += Math.Max(height, number is null ? 0 : BadgeSize) + EntryGap;
                continue;
            }

            if (shown == 0)
            {
                float room = bottom - moreHeight - top;
                int lines = text.Lines.TakeWhile(line => line.Bounds.Bottom <= room).Count();
                if (lines > 0)
                {
                    blocks.Add(new CommentBlock(number, x, top, text, lines));
                    top += text.Lines[lines - 1].Bounds.Bottom;
                }
            }

            break;
        }

        int hidden = comments.Length - shown;
        if (hidden > 0)
        {
            TextLayout more = LayoutMore(hidden);
            blocks.Add(new CommentBlock(null, left, top, more, more.Lines.Count));
        }

        return new CommentsAreaLayout(bounds, blocks, hidden);

        TextLayout LayoutMore(int count)
        {
            string text = "+ " + count.ToString(CultureInfo.InvariantCulture) + " more";
            return page.Request.Caches.TextLayouts.GetOrLayout(
                Input([Line([(text, styles.Body)], styles.Body, 0)], right - left), page.Snapshot.Fonts, SessionFonts.LayoutOptions(page.Options), page.CancellationToken);
        }
    }

    /// <summary>Describes lines of text for the layout; they start at the top left corner of their rectangle.</summary>
    internal static TextLayoutInput Input(IReadOnlyList<LayoutParagraph> paragraphs, float width, LayoutAlignment alignment = default)
    {
        return new TextLayoutInput
        {
            TextRectangle = new SizeF(Math.Max(1, width), 1),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0, Wrap = alignment == default },
            Paragraphs = [.. paragraphs.Select(paragraph => paragraph with { Style = paragraph.Style with { Alignment = alignment } })],
        };
    }

    /// <summary>Makes a paragraph of pieces of text.</summary>
    internal static LayoutParagraph Line(ReadOnlySpan<(string Text, LayoutRunStyle Style)> pieces, LayoutRunStyle end, int index)
    {
        var inlines = new List<LayoutInline>();
        int offset = 0;
        foreach ((string text, LayoutRunStyle style) in pieces)
        {
            if (text.Length > 0)
            {
                inlines.Add(new LayoutInline.Text(text, style, offset, text.Length));
                offset += text.Length;
            }
        }

        return new LayoutParagraph(new LayoutParagraphStyle(), inlines, end, null, index);
    }

    private static float HeightOf(TextLayout text)
    {
        return text.Lines.Count == 0 ? 0 : text.Lines[^1].Bounds.Bottom;
    }

    /// <summary>Describes a comment for the layout: its author and date on a line, and then its text.</summary>
    internal static TextLayoutInput Describe(Comment comment, RenderOptions options, CommentTextStyles styles, float width)
    {
        string author = comment.Author.Name;
        string date = comment.Created is { } created
            ? DateTimeFieldFormatter.Format(FieldType.DateTimeFormat(DateAndTime), TimeZoneInfo.ConvertTime(created, options.Time.LocalTimeZone).DateTime, styles.Language)
            : string.Empty;
        var paragraphs = new List<LayoutParagraph>
        {
            Line([(author, styles.Author), (author.Length > 0 && date.Length > 0 ? "  " : string.Empty, styles.Date), (date, styles.Date)], styles.Author, 0),
        };
        foreach (string line in comment.Text.ReplaceLineEndings("\n").Split('\n', '\v'))
        {
            paragraphs.Add(Line([(line, styles.Body)], styles.Body, paragraphs.Count));
        }

        return Input(paragraphs, width);
    }
}

/// <summary>The styles of the texts of a comments area: the minor Latin font of the theme of the slide, and the language of the presentation.</summary>
/// <param name="Language">The language.</param>
/// <param name="Author">The name of an author.</param>
/// <param name="Date">The date of a comment.</param>
/// <param name="Body">The text of a comment.</param>
/// <param name="Badge">The number of a badge.</param>
internal sealed record CommentTextStyles(string Language, LayoutRunStyle Author, LayoutRunStyle Date, LayoutRunStyle Body, LayoutRunStyle Badge)
{
    // The keys of the paints of CommentTextPainter.
    internal const int BlackKey = 0;
    internal const int GrayKey = 1;
    internal const int WhiteKey = 2;

    internal static CommentTextStyles Create(PageBuildState page)
    {
        return Create(page.Snapshot.Presentation, page.Colors.Theme);
    }

    internal static CommentTextStyles Create(Presentation presentation, EffectiveTheme theme)
    {
        ThemeFontCollection minor = theme.Fonts.Minor;
        var scripts = new ThemeScriptMap(minor.Scripts.Select(static font => new KeyValuePair<string, string>(font.Script, font.Typeface)));
        var fonts = new FontSlotRequests(
            new FontSlotRequest(minor.Latin.Typeface, scripts),
            new FontSlotRequest(minor.EastAsian.Typeface, scripts),
            new FontSlotRequest(minor.ComplexScript.Typeface, scripts));
        string language = PageGeometry.GetDefaultLanguage(presentation);
        LayoutRunStyle Style(float size, bool bold, int key)
        {
            return new LayoutRunStyle { Fonts = fonts, SizePt = size, Bold = bold, Language = language, StyleKey = key };
        }

        return new CommentTextStyles(language, Style(9, true, BlackKey), Style(8, false, GrayKey), Style(9, false, BlackKey), Style(7, true, WhiteKey));
    }
}
