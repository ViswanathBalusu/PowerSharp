// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// The top-level comments of one slide in file order (spec 07 section 3.4, FR-DOM-164, FR-DOM-173). Replies are not in this
/// collection; each is in the <see cref="Comment.Replies"/> of the comment it answers.
/// </summary>
/// <remarks>
/// <para>
/// The slide owns the collection for its whole life; it is never <see langword="null"/> and is empty for a slide without
/// comments. <see cref="Add"/> appends a comment in the storage of <see cref="CommentOptions.Storage"/>, of the presentation's
/// <see cref="Presentation.CommentStorage"/> or, when that keeps each comment as loaded, of the comments the presentation has
/// already (FR-DOM-164). The comments of the whole presentation, replies included, are enumerated by
/// <see cref="Presentation.EnumerateComments"/>.
/// </para>
/// </remarks>
public sealed class SlideCommentCollection : ModelCollection<Comment>
{
    private readonly Slide _slide;

    /// <summary>Initializes the empty comment collection of <paramref name="slide"/>.</summary>
    /// <param name="slide">The slide that owns the comments.</param>
    internal SlideCommentCollection(Slide slide)
        : base(slide)
    {
        _slide = slide;
    }

    /// <summary>
    /// Creates a top-level comment and appends it (FR-DOM-164). The storage is <see cref="CommentOptions.Storage"/> when it names
    /// <see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/>, otherwise the storage of the presentation
    /// (<see cref="Presentation.CommentStorage"/>; when that is <see cref="CommentStorage.AsLoaded"/>, the storage of the first
    /// comment of the presentation in document order, or <see cref="CommentStorage.Modern"/> when it has none). The creation time
    /// is <see cref="CommentOptions.Created"/> or, when that is not given, the current time of the presentation's
    /// <see cref="TimeProvider"/>. The comment gets the next ref number and is listed in <see cref="CommentAuthor.Comments"/>.
    /// </summary>
    /// <param name="author">The author, one of <see cref="Presentation.CommentAuthors"/> of the slide's presentation.</param>
    /// <param name="text">The text of the comment; may be empty.</param>
    /// <param name="options">The optional storage, creation time and position, or <see langword="null"/> for the defaults.</param>
    /// <returns>The new comment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not an author of the presentation of this slide, for example because it was removed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="CommentOptions.Storage"/> is not a defined <see cref="CommentStorage"/>.</exception>
#pragma warning disable RS0026 // A single new overload; the options parameter is optional by the specification of FR-DOM-164.
    public Comment Add(CommentAuthor author, string text, CommentOptions? options = null)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(text);
        Presentation presentation = _slide.HomePresentation;
        ThrowIfForeignAuthor(presentation, author);
        CommentStorage requested = options?.Storage ?? CommentStorage.AsLoaded;
        if (!Enum.IsDefined(requested))
        {
            throw new ArgumentOutOfRangeException(nameof(options), requested, "The comment storage is not a defined CommentStorage value.");
        }

        CommentStorage storage = presentation.ResolveCommentStorage(requested);
        DateTimeOffset created = options?.Created ?? presentation.TimeProvider.GetUtcNow();
        return AddCore(author, text, storage, created, options?.Position);
    }

    /// <summary>
    /// Appends a comment as a format reader reads it: the storage, the creation time and the position are exactly those of the
    /// file, the creation time may be missing, and the presentation's storage choice is not consulted.
    /// </summary>
    /// <param name="author">The author, an author of the presentation of the slide.</param>
    /// <param name="text">The text.</param>
    /// <param name="storage"><see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/>.</param>
    /// <param name="created">The creation time, or <see langword="null"/> when the file has none.</param>
    /// <param name="position">The marker position, or <see langword="null"/>.</param>
    /// <returns>The new comment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="author"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="author"/> is not an author of the presentation of the slide.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="storage"/> is <see cref="CommentStorage.AsLoaded"/> or not defined.</exception>
    internal Comment AddLoaded(CommentAuthor author, string text, CommentStorage storage, DateTimeOffset? created, Point2D? position)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(text);
        if (storage is not (CommentStorage.Legacy or CommentStorage.Modern))
        {
            throw new ArgumentOutOfRangeException(nameof(storage), storage, "A comment is stored as Legacy or Modern.");
        }

        ThrowIfForeignAuthor(_slide.HomePresentation, author);
        return AddCore(author, text, storage, created, position);
    }

    /// <summary>Enumerates the comments of this slide depth-first: each top-level comment followed by its replies (FR-DOM-173).</summary>
    /// <returns>The comments in order.</returns>
    internal IEnumerable<Comment> EnumerateDepthFirst()
    {
        foreach (Comment comment in this)
        {
            yield return comment;
            foreach (Comment reply in comment.Replies)
            {
                yield return reply;
            }
        }
    }

    /// <summary>Checks that <paramref name="author"/> is currently an author of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="author">The author to check.</param>
    /// <exception cref="ArgumentException">The author is not in the comment authors of the presentation (INV-DOM-6).</exception>
    internal static void ThrowIfForeignAuthor(Presentation presentation, CommentAuthor author)
    {
        if (!ReferenceEquals(author.Presentation, presentation))
        {
            throw new ArgumentException(
                "The comment author '" + author.Name + "' is not one of the comment authors of this presentation. "
                + "Create the author with Presentation.CommentAuthors.Add; a removed author cannot write comments.",
                nameof(author));
        }
    }

    private Comment AddCore(CommentAuthor author, string text, CommentStorage storage, DateTimeOffset? created, Point2D? position)
    {
        var comment = new Comment(_slide.HomePresentation.AllocateCommentRefNumber(), author, text, storage, created, position);
        AttachLast(comment);
        author.RegisterComment(comment);
        return comment;
    }
}
