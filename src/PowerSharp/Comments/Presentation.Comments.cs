// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

// The comment storage choice, the comment enumeration, the ref numbers of comments and the clock of the presentation
// (spec 07 section 3.4, FR-DOM-164, FR-DOM-173, FR-DOM-174, T07.04.02). A separate file keeps this block apart from the page and
// settings members of Presentation.cs; the comment authors are in Presentation.CommentAuthors.cs.
public sealed partial class Presentation
{
    /// <summary>The <see cref="CommentStorage"/> of a new presentation: <see cref="CommentStorage.Modern"/> (decision D-025, proposed default).</summary>
    internal const CommentStorage DefaultNewCommentStorage = CommentStorage.Modern;

    private CommentStorage _commentStorage = CommentStorage.AsLoaded;
    private int _lastCommentRefNumber;

    /// <summary>
    /// Gets or sets the storage that comments are written in (FR-DOM-164, FR-DOM-170): <see cref="CommentStorage.Modern"/> for a
    /// presentation made by <c>Create</c> (D-025), <see cref="CommentStorage.AsLoaded"/> for a loaded one. New comments take
    /// this storage; with <see cref="CommentStorage.AsLoaded"/> they take the storage of the first comment of the presentation in
    /// document order, or <see cref="CommentStorage.Modern"/> when there is none. <see cref="CommentStorage.Legacy"/> and
    /// <see cref="CommentStorage.Modern"/> also make saving convert the comments of the other storage (T07.04.06); the setter
    /// itself converts nothing.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The new value is not a defined <see cref="CommentStorage"/>. Nothing changes.</exception>
    public CommentStorage CommentStorage
    {
        get => _commentStorage;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The comment storage is not a defined CommentStorage value.");
            }

            if (_commentStorage == value)
            {
                return;
            }

            JournalField(ref _commentStorage);
            _commentStorage = value;
            _versionStamp.Record(ChangeKind.Property, this, null);
        }
    }

    /// <summary>
    /// Gets the clock that new comments and other time-stamped content take the current time from: the
    /// <see cref="CreateOptions.TimeProvider"/> of <c>Create</c> or the <see cref="LoadOptions.TimeProvider"/> of <c>Load</c>
    /// (IR-ARC-009). <see cref="System.TimeProvider.System"/> for a presentation made without options.
    /// </summary>
    internal TimeProvider TimeProvider { get; set; } = TimeProvider.System;

    /// <summary>
    /// Enumerates every comment of the presentation depth-first in slide order: the top-level comments of the first slide each
    /// followed by its replies, then those of the next slide, and so on (FR-DOM-173). The enumeration is lazy and throws
    /// <see cref="InvalidOperationException"/> when a slide's comments change while it runs. Comments of slides that were removed
    /// from the presentation are not included.
    /// </summary>
    /// <returns>The comments in order.</returns>
    public IEnumerable<Comment> EnumerateComments()
    {
        foreach (Slide slide in _slides)
        {
            if (slide.CommentsOrNull is not { } comments)
            {
                continue;
            }

            foreach (Comment comment in comments.EnumerateDepthFirst())
            {
                yield return comment;
            }
        }
    }

    /// <summary>
    /// Applies the options of <c>Create</c> that this partial owns: the clock and the default comment storage of a new
    /// presentation. The version stays at its initial value.
    /// </summary>
    /// <param name="options">The validated options.</param>
    internal void ApplyCommentCreateOptions(CreateOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        TimeProvider = options.TimeProvider;
        _commentStorage = DefaultNewCommentStorage;
    }

    /// <summary>Gives the storage a new comment gets when <paramref name="requested"/> is the storage that was asked for (FR-DOM-164).</summary>
    /// <param name="requested">The storage asked for; <see cref="CommentStorage.AsLoaded"/> asks for the presentation's choice.</param>
    /// <returns><see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/>.</returns>
    internal CommentStorage ResolveCommentStorage(CommentStorage requested)
    {
        if (requested != CommentStorage.AsLoaded)
        {
            return requested;
        }

        if (_commentStorage != CommentStorage.AsLoaded)
        {
            return _commentStorage;
        }

        foreach (Comment comment in EnumerateComments())
        {
            return comment.Storage;
        }

        return CommentStorage.Modern;
    }

    /// <summary>
    /// Allocates the ref number of a new comment (FR-DOM-174): one greater than the last number given, starting at 1. The format
    /// readers create their comments in document order, so the numbers follow the document; a number is never given twice, except one
    /// that a rolled-back transaction gave, which no comment can come back with.
    /// </summary>
    /// <returns>The ref number.</returns>
    /// <exception cref="InvalidOperationException">All 2,147,483,647 numbers are used.</exception>
    internal int AllocateCommentRefNumber()
    {
        if (_lastCommentRefNumber == int.MaxValue)
        {
            throw new InvalidOperationException("The presentation has used every comment ref number.");
        }

        int previous = _lastCommentRefNumber++;
        _versionStamp.AllocatorJournal?.CounterAdvanced(this, ref _lastCommentRefNumber, previous);
        return _lastCommentRefNumber;
    }
}
