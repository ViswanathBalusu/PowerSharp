// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>Compares the notes text and the comments (text, author, status) of two matched slides. Comments are paired by their number.</summary>
internal sealed class NotesCommentsDetector : IChangeDetector<Slide>
{
    public void Detect(Slide before, Slide after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var beforeSlide = ElementRef.Of(before);
        var afterSlide = ElementRef.Of(after);
        if ((options.Scopes & DiffScopes.Notes) != 0)
        {
            new ChangeSink(changes, DiffElementKind.Notes, beforeSlide, afterSlide).Content("notes.text", before.Notes?.Text ?? string.Empty, after.Notes?.Text ?? string.Empty, options);
        }

        if ((options.Scopes & DiffScopes.Comments) == 0)
        {
            return;
        }

        Dictionary<Comment, Comment> pairs = CommentMatcher.Match(before.Comments, after.Comments);
        var old = pairs.ToDictionary(static pair => pair.Value, static pair => pair.Key);
        foreach (Comment now in after.Comments)
        {
            if (!old.TryGetValue(now, out Comment? was))
            {
                changes.Add(DiffChange.Added(DiffElementKind.Comment, ElementRef.Of(now), ChangeSink.Quote(now.Text)));
                continue;
            }

            var sink = new ChangeSink(changes, DiffElementKind.Comment, ElementRef.Of(was), ElementRef.Of(now));
            sink.Content("text", was.Text, now.Text, options);
            sink.Text("author", was.Author.Name, now.Author.Name);
            sink.Text("status", was.Status?.ToString(), now.Status?.ToString());
            sink.Number("replyCount", was.Replies.Count, now.Replies.Count);
            for (int i = 0; i < was.Replies.Count && i < now.Replies.Count; i++)
            {
                sink.Content(string.Create(CultureInfo.InvariantCulture, $"replies[{i}].text"), was.Replies[i].Text, now.Replies[i].Text, options);
            }
        }

        foreach (Comment gone in before.Comments.Where(comment => !pairs.ContainsKey(comment)).OrderBy(static comment => comment.RefNumber))
        {
            changes.Add(DiffChange.Removed(DiffElementKind.Comment, ElementRef.Of(gone), ChangeSink.Quote(gone.Text)));
        }
    }
}
