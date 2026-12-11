// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// The optional values of <see cref="SlideCommentCollection.Add"/> (FR-DOM-164). Every member that is
/// <see langword="null"/> takes the documented default.
/// </summary>
public sealed record CommentOptions
{
    /// <summary>
    /// Gets the storage of the new comment. <see langword="null"/> and <see cref="CommentStorage.AsLoaded"/> both take the storage
    /// of the presentation: its <see cref="Presentation.CommentStorage"/>, or, when that is <see cref="CommentStorage.AsLoaded"/>,
    /// the storage of its first comment, or <see cref="CommentStorage.Modern"/> when it has none.
    /// </summary>
    public CommentStorage? Storage { get; init; }

    /// <summary>
    /// Gets the time the comment was written. <see langword="null"/> takes the current time from the <see cref="TimeProvider"/> the
    /// presentation was created or loaded with.
    /// </summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>
    /// Gets the position of the comment marker, relative to the top-left corner of the slide. <see langword="null"/> leaves the
    /// comment without a position.
    /// </summary>
    public Point2D? Position { get; init; }
}
