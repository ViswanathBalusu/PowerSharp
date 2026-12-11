// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// What a modern comment is attached to (spec 07 section 3.4, FR-DOM-167): the slide, a shape, a range of the text of a shape,
/// or something the model does not interpret. It is one of <see cref="SlideAnchor"/>, <see cref="ShapeAnchor"/>,
/// <see cref="TextRangeAnchor"/> and <see cref="UnknownAnchor"/>; the set is closed. Anchors are immutable values: two anchors with
/// the same members are equal.
/// </summary>
/// <remarks>
/// <para>
/// An anchor set through <see cref="Comment.Anchor"/> has to refer to elements of the comment's own slide; the check is described
/// there. A shape that is removed from the slide takes its comments' anchors with it: the comments are retargeted to a
/// <see cref="SlideAnchor"/> and <c>PS0709</c> is reported (FR-DOM-168).
/// </para>
/// <para>
/// In the file, <see cref="SlideAnchor"/> is <c>pc:sldMkLst</c>, <see cref="ShapeAnchor"/> is <c>ac:deMkLst</c> and
/// <see cref="TextRangeAnchor"/> is <c>ac:txMkLst</c> of <c>[MS-PPTX]</c> (SR-DOM-054).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract record CommentAnchor
{
    // The derived types are the four of this file, so the readers, the writers and the converter can switch over them
    // exhaustively. The constructor is closed to other assemblies; the copy constructor of a record that is not sealed cannot be.
    private protected CommentAnchor()
    {
    }
}

/// <summary>
/// The comment is attached to the slide as a whole (<c>pc:sldMkLst</c>). Every legacy comment has it, and so does a modern comment
/// that was made without an anchor or whose anchor was retargeted (FR-DOM-167, FR-DOM-168).
/// </summary>
public sealed record SlideAnchor : CommentAnchor;

/// <summary>
/// The comment is attached to one shape of its slide (<c>ac:deMkLst</c> ending in <c>ac:spMk@id@creationId</c>, or another drawing
/// moniker, FR-DOM-167).
/// </summary>
/// <param name="ShapeId">The <see cref="PowerSharp.Shapes.Shape.Id"/> of the shape, in the shape tree of the slide, a group's children included.</param>
/// <param name="CreationId">
/// The <see cref="PowerSharp.Shapes.Shape.CreationId"/> (<c>a16:creationId</c>) the file names for the shape, or <see langword="null"/>
/// when it names none. When both the anchor and the shape have one, they have to be equal.
/// </param>
public sealed record ShapeAnchor(uint ShapeId, Guid? CreationId) : CommentAnchor;

/// <summary>
/// The comment is attached to a range of the text of one shape of its slide (<c>ac:txMkLst</c> with <c>ac:txMk@cp@len</c>,
/// FR-DOM-167).
/// </summary>
/// <param name="ShapeId">The <see cref="PowerSharp.Shapes.Shape.Id"/> of the shape that holds the text.</param>
/// <param name="CreationId">The creation ID the file names for the shape, or <see langword="null"/>; see <see cref="ShapeAnchor"/>.</param>
/// <param name="Start">The position of the first character of the range, in UTF-16 code units from the start of the text of the shape.</param>
/// <param name="Length">The length of the range in UTF-16 code units.</param>
public sealed record TextRangeAnchor(uint ShapeId, Guid? CreationId, int Start, int Length) : CommentAnchor;

/// <summary>
/// An anchor the model does not interpret, kept so that it is written back as read (<c>p188:unknownAnchor</c>, FR-DOM-167). It
/// refers to nothing the model tracks, so it is never retargeted by a shape deletion.
/// </summary>
/// <param name="RawXml">The XML of the anchor as the file holds it; never empty.</param>
public sealed record UnknownAnchor(string RawXml) : CommentAnchor;
