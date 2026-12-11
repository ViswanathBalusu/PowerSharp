// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;

namespace PowerSharp;

/// <summary>
/// Converts the comments of a presentation between the legacy (<c>p:cm</c>) and the modern threaded (<c>p188:cm</c>) storage
/// (spec 07 section 6.8, FR-DOM-170, FR-DOM-171). The writers call it before they save with the presentation's
/// <see cref="Presentation.CommentStorage"/>; <c>convertComments</c> calls it with the storage the caller asked for.
/// </summary>
/// <remarks>
/// <para>
/// The model holds both storages in one <see cref="Comment"/>, so a conversion keeps the comment, its ref number, its author,
/// its replies and its position, and changes only what the storage needs. Replies stay in the reply list of their top-level
/// comment, which is how modern storage threads them and what the <c>p15:threadingInfo</c> of legacy replies stands for.
/// </para>
/// <para>
/// To modern: each author gets a <see cref="CommentAuthor.ModernId"/> and each comment a <see cref="Comment.ModernId"/>, both
/// deterministic, if it has none. The status is <see cref="CommentStatus.Active"/> and the anchor the slide, as for every legacy
/// comment; the text becomes plain paragraphs. A modern comment next to it keeps its rich body (FR-DOM-171).
/// </para>
/// <para>
/// To legacy: each author gets a <see cref="CommentAuthor.LegacyId"/> and each comment an index, <c>lastIdx + 1</c> of its
/// author in document order (FR-DOM-169), if it has none. The creation time is written in UTC and the position in whole eighth
/// points. The status, a shape or text range anchor, the rich body, the dates, the assignment, the completion and the title are
/// dropped, and one <c>PS0721</c> per slide reports that it happened. Spec 07 section 6.8 also lets a shape anchor give the
/// position of the anchored shape's top-left corner; shapes have no frame in the model yet, so the position the comment has is
/// kept.
/// </para>
/// </remarks>
internal static class CommentStorageConverter
{
    /// <summary>
    /// Converts every comment of <paramref name="presentation"/> that is not stored as <paramref name="target"/> (FR-DOM-170).
    /// <see cref="CommentStorage.AsLoaded"/> converts nothing. Every comment that is switched notifies its change as any edit does, and a presentation
    /// that has nothing to convert is not changed.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="target"><see cref="CommentStorage.Legacy"/>, <see cref="CommentStorage.Modern"/> or <see cref="CommentStorage.AsLoaded"/>.</param>
    /// <returns>The number of comments and replies converted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a defined <see cref="CommentStorage"/>.</exception>
    internal static int Convert(Presentation presentation, CommentStorage target)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (!Enum.IsDefined(target))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The comment storage is not a defined CommentStorage value.");
        }

        if (target == CommentStorage.AsLoaded)
        {
            return 0;
        }

        List<(Slide Slide, List<Comment> Comments)> pending = CollectPending(presentation, target);
        if (pending.Count == 0)
        {
            return 0;
        }

        int converted = 0;
        using var mutation = MutationScope.Begin(presentation.VersionStamp);
        foreach ((Slide slide, List<Comment> comments) in pending)
        {
            bool lost = false;
            foreach (Comment comment in comments)
            {
                bool switched = comment.Storage != target;
                lost |= target == CommentStorage.Modern ? ToModern(presentation, comment) : ToLegacy(presentation, comment);
                converted += switched ? 1 : 0;
            }

            if (lost && presentation.EditDiagnostics is { } reporter)
            {
                string slideId = slide.Id.ToString(CultureInfo.InvariantCulture);
                reporter.Report(
                    DiagnosticDescriptors.CommentConversionLoss,
                    deduplicationKey: "commentConversionLoss:" + slideId,
                    elementRef: "slide:" + slideId);
            }
        }

        return converted;
    }

    // The comments to convert per slide, in document order: slides in order, each top-level comment followed by its replies.
    private static List<(Slide Slide, List<Comment> Comments)> CollectPending(Presentation presentation, CommentStorage target)
    {
        var pending = new List<(Slide, List<Comment>)>();
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.CommentsOrNull is not { } collection)
            {
                continue;
            }

            List<Comment>? comments = null;
            foreach (Comment comment in collection.EnumerateDepthFirst())
            {
                if (comment.Storage != target || (target == CommentStorage.Legacy && comment.LegacyIdx is null))
                {
                    (comments ??= []).Add(comment);
                }
            }

            if (comments is not null)
            {
                pending.Add((slide, comments));
            }
        }

        return pending;
    }

    private static bool ToModern(Presentation presentation, Comment comment)
    {
        presentation.CommentAuthors.EnsureModernId(comment.Author);
        comment.ModernId ??= presentation.Ids.NewCommentId();
        comment.SwitchToModern();
        return false;
    }

    private static bool ToLegacy(Presentation presentation, Comment comment)
    {
        presentation.CommentAuthors.EnsureLegacyId(comment.Author);
        comment.LegacyIdx ??= comment.Author.LegacyIndexes.Allocate();
        return comment.SwitchToLegacy();
    }
}
