// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The two ways a presentation file stores comments, and the choice of keeping each comment as it was found (spec 07 section
/// 3.4, FR-DOM-164, FR-DOM-170).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Legacy"/> is the classic <c>p:cmLst</c> storage of ECMA-376 Part 1 section 19.4: one flat list of comments per
/// slide, replies linked through <c>p15:threadingInfo</c>. <see cref="Modern"/> is the threaded <c>p188:cmLst</c> storage of
/// [MS-PPTX]: comments with replies, status and anchors. A <see cref="Comment"/> always has <see cref="Legacy"/> or
/// <see cref="Modern"/> as its <see cref="Comment.Storage"/>; <see cref="AsLoaded"/> is only a value of
/// <see cref="Presentation.CommentStorage"/> and of <see cref="CommentOptions.Storage"/>.
/// </para>
/// </remarks>
public enum CommentStorage
{
    /// <summary>
    /// Keep each comment in the storage it has. For a new comment the presentation chooses: the storage of the first comment of the
    /// presentation in document order, or <see cref="Modern"/> when it has no comments.
    /// </summary>
    AsLoaded = 0,

    /// <summary>The classic <c>p:cmLst</c> storage, readable by PowerPoint 2016 and earlier.</summary>
    Legacy = 1,

    /// <summary>The threaded <c>p188:cmLst</c> storage of Microsoft 365.</summary>
    Modern = 2,
}
