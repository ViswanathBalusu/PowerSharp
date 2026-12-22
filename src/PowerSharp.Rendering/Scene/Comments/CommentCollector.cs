// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>One thread of a comments area.</summary>
/// <param name="Comment">The comment.</param>
/// <param name="Number">The number of its marker, from 1 in list order.</param>
/// <param name="Replies">The replies that are listed under it, oldest first.</param>
internal sealed record CommentEntry(Comment Comment, int Number, IReadOnlyList<Comment> Replies);

/// <summary>Lists the legacy and modern comments of a slide in the order of a comments area (FR-SCN-301, FR-SCN-302).</summary>
internal static class CommentCollector
{
    // The name that the readers give an author whom a file names but does not declare (PS0707).
    private const string PlaceholderName = "Unknown";

    /// <summary>
    /// Lists the comments by anchor position, top to bottom and then left to right, and then by creation time. A comment without a position
    /// is at the corner of the slide and one without a time comes first; equal comments keep their order in the slide. A thread whose first
    /// comment is not listed is left out with its replies.
    /// </summary>
    internal static IReadOnlyList<CommentEntry> Collect(Slide slide, CommentsAreaOptions options)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(options);
        bool IsListed(Comment comment)
        {
            return options.ShowCommentsWithoutAuthor || HasAuthor(comment.Author);
        }

        return
        [
            .. slide.Comments
                .Where(IsListed)
                .OrderBy(static comment => (comment.Position?.Y ?? Length.Zero).Emu)
                .ThenBy(static comment => (comment.Position?.X ?? Length.Zero).Emu)
                .ThenBy(static comment => comment.Created)
                .Select((comment, index) => new CommentEntry(
                    comment,
                    index + 1,
                    options.IncludeReplies ? [.. comment.Replies.Where(IsListed).OrderBy(static reply => reply.Created)] : [])),
        ];
    }

    private static bool HasAuthor(CommentAuthor author)
    {
        return author.Name.Length > 0 && !(author.Name == PlaceholderName && author.Initials.Length == 0);
    }
}
