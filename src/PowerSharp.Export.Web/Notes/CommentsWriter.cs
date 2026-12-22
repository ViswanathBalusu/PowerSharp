// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Web.Notes;

/// <summary>
/// Writes the comments of a slide and the numbers on the slide that lead to them (T30.06.02, FR-WEB-081, FR-WEB-082, SR-WEB-006). Their order and numbers are those
/// that the comments area of a rendered slide has.
/// </summary>
internal sealed class CommentsWriter
{
    private readonly HtmlExportSession _session;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public CommentsWriter(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Lists the comments of a slide that are written.</summary>
    public IReadOnlyList<CommentEntry> Collect(SlideEntry slide)
    {
        return _session.Options.Notes.Comments == HtmlSidePlacement.None
            ? []
            : CommentCollector.Collect(slide.Slide, new CommentsAreaOptions { ShowCommentsWithoutAuthor = _session.Options.Notes.CommentsWithoutAuthor, IncludeReplies = true });
    }

    /// <summary>Writes the comments.</summary>
    public void Write(HtmlWriter writer, SlideEntry slide, IReadOnlyList<CommentEntry> comments)
    {
        _ = writer.StartElement("section").Attribute("class", "ps-comments").Attribute("aria-label", "Comments").NewLine();
        NotesWriter.WriteCaption(writer, _session, "Comments");
        foreach (CommentEntry entry in comments)
        {
            BeginComment(writer, entry.Comment, GetId(slide, entry), entry.Number);
            foreach (Comment reply in entry.Replies)
            {
                BeginComment(writer, reply, null, null);
                _ = writer.EndElement().NewLine();
            }

            _ = writer.EndElement().NewLine();
        }

        _ = writer.EndElement().NewLine();
    }

    /// <summary>Writes the numbers of the comments that have a place on the slide.</summary>
    /// <param name="writer">The writer, inside the positioned container.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="comments">Its comments.</param>
    public void WriteMarkers(HtmlWriter writer, SlideEntry slide, IReadOnlyList<CommentEntry> comments)
    {
        SlideSize size = _session.Presentation.SlideSize;
        foreach (CommentEntry entry in comments)
        {
            if (entry.Comment.Position is not { } position)
            {
                continue;
            }

            double left = Math.Clamp(position.X.ToPoints() / size.Width.ToPoints(), 0d, 1d) * 100d;
            double top = Math.Clamp(position.Y.ToPoints() / size.Height.ToPoints(), 0d, 1d) * 100d;
            string number = entry.Number.ToString(CultureInfo.InvariantCulture);
            _ = writer.StartElement("a").Attribute("class", "ps-marker").UrlAttribute("href", "#" + GetId(slide, entry)).Attribute("aria-label", "Comment " + number);
            _session.WriteStyleAttribute(writer, string.Create(CultureInfo.InvariantCulture, $"left:min({left:0.###}%,100% - 1.75rem);top:min({top:0.###}%,100% - 1.75rem)"));
            _ = writer.Text(number).EndElement();
        }
    }

    private static string GetId(SlideEntry slide, CommentEntry entry)
    {
        return FormattableString.Invariant($"{slide.Anchor}-comment-{entry.Number}");
    }

    private static void BeginComment(HtmlWriter writer, Comment comment, string? id, int? number)
    {
        _ = writer.StartElement("article");
        if (id is not null)
        {
            _ = writer.Attribute("id", id);
        }

        if (ElementRef.TryOf(comment, out ElementRef? reference))
        {
            _ = writer.Attribute("data-ref", reference.ToString());
        }

        _ = writer.NewLine().StartElement("p").Attribute("class", "ps-comment-head");
        if (number is { } value)
        {
            _ = writer.StartElement("span").Attribute("class", "ps-number").Text(value.ToString(CultureInfo.InvariantCulture)).EndElement().Text(" ");
        }

        string author = HtmlExportSession.OneLine(comment.Author.Name);
        if (author.Length != 0)
        {
            _ = writer.StartElement("strong").Text(author).EndElement().Text(" ");
        }

        if (comment.Created is { } created)
        {
            DateTime time = created.UtcDateTime;
            _ = writer.StartElement("time").Attribute("datetime", time.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            _ = writer.Text(time.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)).EndElement();
        }

        _ = writer.EndElement().NewLine();
        foreach (string line in comment.Text.ReplaceLineEndings("\n").Split('\n', '\v'))
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                _ = writer.StartElement("p").Text(line).EndElement().NewLine();
            }
        }
    }
}
