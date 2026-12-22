// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>A heading, a comment or a reply on a page with comments, or the lines of it that are there.</summary>
/// <param name="Number">The number of the badge before it, or <see langword="null"/> for none.</param>
/// <param name="Left">The left edge of the text on the page.</param>
/// <param name="Top">The top of the first line on the page.</param>
/// <param name="Text">The text.</param>
/// <param name="FirstLine">The index of the first line that is shown.</param>
/// <param name="LineCount">The number of lines that are shown.</param>
internal sealed record HandoutCommentBlock(int? Number, float Left, float Top, TextLayout Text, int FirstLine, int LineCount)
{
    /// <summary>Gets a value indicating whether the block is the number of a slide.</summary>
    internal bool IsHeading { get; init; }
}

/// <summary>
/// The pages with the comments of all slides that follow the pages of a handout (FR-SCN-325, spec 24 section 6.14). Every slide with comments has a heading with its number;
/// the comments look as in the area next to a slide and flow from page to page.
/// </summary>
internal static class HandoutCommentPages
{
    private const float HeadingSize = 11f;
    private const float SlideGap = 12f;

    private static readonly CommentsAreaOptions s_options = new();

    /// <summary>Divides the comments of slides into pages; there are none without comments.</summary>
    /// <param name="request">A page of the handout.</param>
    /// <param name="slides">The indexes of the slides in the order of the handout.</param>
    /// <param name="ct">A token that cancels the layout.</param>
    internal static IReadOnlyList<IReadOnlyList<HandoutCommentBlock>> GetPages(PageBuildRequest request, HandoutSlides slides, CancellationToken ct)
    {
        return request.Caches.HandoutComments.GetOrAdd(slides, () => Divide(request, slides, ct));
    }

    /// <summary>Draws the comments of a page.</summary>
    internal static void Emit(PageBuildState page, IReadOnlyList<HandoutCommentBlock> blocks)
    {
        using BuilderScope artifact = page.Builder.Artifact(ArtifactKind.Layout);
        var painter = new CommentTextPainter(page);
        foreach (HandoutCommentBlock block in blocks)
        {
            if (page.Budget.IsCommandBudgetSpent())
            {
                return;
            }

            if (block.Number is { } number)
            {
                const float Radius = CommentsAreaLayout.BadgeSize / 2;
                painter.DrawBadge(number, new Vector2(block.Left - CommentsAreaLayout.BadgeGap - Radius, block.Top + Radius));
            }

            painter.DrawText(block.Text, new Vector2(block.Left, block.Top - block.Text.Lines[block.FirstLine].Bounds.Y), block.LineCount, block.FirstLine);
        }
    }

    private static List<IReadOnlyList<HandoutCommentBlock>> Divide(PageBuildRequest request, HandoutSlides slides, CancellationToken ct)
    {
        RectangleF area = HandoutGrid.GetArea(PageGeometry.GetSize(request));
        Entry[] entries = [.. Describe(request, slides, area, ct)];
        var pages = new List<IReadOnlyList<HandoutCommentBlock>>();
        var blocks = new List<HandoutCommentBlock>();
        float top = area.Y;
        for (int i = 0; i < entries.Length; i++)
        {
            Entry entry = entries[i];
            if (entry.IsHeading && blocks.Count > 0)
            {
                top += SlideGap;
            }

            // A heading stays with the comment below it. What fits on a page is not divided.
            float needed = entry.Height + (entry.IsHeading ? CommentsAreaLayout.EntryGap + entries[i + 1].Height : 0);
            bool isHigher = needed > area.Height;
            if (blocks.Count > 0 && top + (isHigher ? entry.Height * (entry.IsHeading ? 3 : 1) : needed) > area.Bottom && !(isHigher && !entry.IsHeading && blocks[^1].IsHeading))
            {
                StartPage();
            }

            int first = 0;
            while (first < entry.Text.Lines.Count)
            {
                ct.ThrowIfCancellationRequested();
                float start = entry.Text.Lines[first].Bounds.Y;
                int count = entry.Text.Lines.Skip(first).TakeWhile(line => top + line.Bounds.Bottom - start <= area.Bottom).Count();
                if (count == 0 && blocks.Count > 0)
                {
                    StartPage();
                    continue;
                }

                // A page shows at least one line, also when it is too low for it.
                count = Math.Max(1, count);
                blocks.Add(new HandoutCommentBlock(first == 0 ? entry.Number : null, entry.Left, top, entry.Text, first, count) { IsHeading = entry.IsHeading });
                first += count;
                top += Math.Max(entry.Text.Lines[first - 1].Bounds.Bottom - start, first == count && entry.Number is not null ? CommentsAreaLayout.BadgeSize : 0) + CommentsAreaLayout.EntryGap;
            }
        }

        if (blocks.Count > 0)
        {
            pages.Add(blocks);
        }

        return pages;

        void StartPage()
        {
            pages.Add(blocks);
            blocks = [];
            top = area.Y;
        }
    }

    private static IEnumerable<Entry> Describe(PageBuildRequest request, HandoutSlides slides, RectangleF area, CancellationToken ct)
    {
        SessionSnapshot snapshot = request.Snapshot;
        var styles = CommentTextStyles.Create(snapshot.Presentation, request.Colors.Theme);
        LayoutRunStyle headingStyle = styles.Author with { SizePt = HeadingSize };
        TextLayoutOptions options = SessionFonts.LayoutOptions(snapshot.Options);
        float left = area.X + CommentsAreaLayout.BadgeSize + CommentsAreaLayout.BadgeGap;
        foreach (int index in slides.Indexes.Where(index => index < snapshot.Presentation.Slides.Count))
        {
            Slide slide = snapshot.Presentation.Slides[index];
            IReadOnlyList<CommentEntry> threads = CommentCollector.Collect(slide, s_options);
            if (threads.Count == 0)
            {
                continue;
            }

            string heading = "Slide " + slide.Number.ToString(CultureInfo.InvariantCulture);
            yield return new Entry(true, null, area.X, Layout(CommentsAreaLayout.Input([CommentsAreaLayout.Line([(heading, headingStyle)], headingStyle, 0)], area.Width)));
            foreach (CommentEntry thread in threads)
            {
                yield return Comment(thread.Comment, thread.Number, left);
                foreach (Comment reply in thread.Replies)
                {
                    yield return Comment(reply, null, left + CommentsAreaLayout.ReplyIndent);
                }
            }
        }

        Entry Comment(Comment comment, int? number, float x)
        {
            return new Entry(false, number, x, Layout(CommentsAreaLayout.Describe(comment, snapshot.Options, styles, area.Right - x)));
        }

        TextLayout Layout(TextLayoutInput input)
        {
            return request.Caches.TextLayouts.GetOrLayout(input, snapshot.Fonts, options, ct);
        }
    }

    private sealed record Entry(bool IsHeading, int? Number, float Left, TextLayout Text)
    {
        internal float Height => Math.Max(Text.Lines.Count == 0 ? 0 : Text.Lines[^1].Bounds.Bottom, Number is null ? 0 : CommentsAreaLayout.BadgeSize);
    }
}
