// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The comment authors of the presentation (spec 07 section 3.4, T07.04.01). A separate file keeps this block apart from the
// page and settings members of Presentation.cs; the comment storage, the comment enumeration and the slide comment collections
// follow with T07.04.02.
public sealed partial class Presentation
{
    // Created on first use so that a presentation that never reads its comment authors pays nothing. Published with a
    // compare-and-swap so that concurrent readers of an unmodified presentation (FR-ARC-070) see one collection.
    private CommentAuthorCollection? _commentAuthors;

    /// <summary>
    /// Gets the authors of the comments of the presentation, legacy and modern (FR-DOM-160, FR-DOM-161). Never
    /// <see langword="null"/>; the presentation owns the collection for its whole life.
    /// </summary>
    public CommentAuthorCollection CommentAuthors
    {
        get
        {
            CommentAuthorCollection? existing = Volatile.Read(ref _commentAuthors);
            if (existing is not null)
            {
                return existing;
            }

            var created = new CommentAuthorCollection(this);
            return Interlocked.CompareExchange(ref _commentAuthors, created, null) ?? created;
        }
    }

    // For reads that must not create the collection, such as lint rules.
    internal CommentAuthorCollection? CommentAuthorsOrNull => Volatile.Read(ref _commentAuthors);
}
