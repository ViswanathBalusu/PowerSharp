// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Checks that a comment anchor refers to elements of the comment's slide and retargets the comments of a shape that is deleted
/// (spec 07 section 3.4, FR-DOM-167, FR-DOM-168).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Comment.Anchor"/> calls <see cref="ThrowIfCannotAnchor"/> before it stores a value. The shape collections call
/// <see cref="OnShapeRemoved"/> when a shape leaves them, so that every way of deleting a shape (<c>Remove</c>, <c>RemoveAt</c>,
/// <c>Clear</c>, the removal of an emptied group) retargets the comments of the shape and of the shapes inside it. The format
/// readers call <see cref="RetargetToSlide"/> for the anchors of the file that name a shape that is not there.
/// </para>
/// </remarks>
internal static class CommentAnchorTracker
{
    /// <summary>
    /// Checks that <paramref name="anchor"/> may become the anchor of <paramref name="comment"/>: the comment is a modern top-level
    /// comment (a legacy comment can only be anchored to its slide and a reply follows its thread), a shape or text range anchor names
    /// a shape of the comment's slide, a text range lies in the non-negative range of an <see cref="int"/>, and the raw XML of an
    /// unknown anchor is not empty. The range is not compared with the text of the shape: the text may change after the comment
    /// was written and editors keep stale ranges.
    /// </summary>
    /// <param name="comment">The comment.</param>
    /// <param name="anchor">The anchor to check.</param>
    /// <exception cref="InvalidOperationException">
    /// The comment is a reply or a legacy comment and the anchor is not a <see cref="SlideAnchor"/>, or the comment is no longer on a
    /// slide, so that a shape cannot be looked up.
    /// </exception>
    /// <exception cref="ArgumentException">The anchor names a shape that is not on the slide, or has a creation ID the shape does not have, or is an unknown anchor without XML.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The start or the length of a text range is negative, or the range ends beyond the largest <see cref="int"/>.</exception>
    internal static void ThrowIfCannotAnchor(Comment comment, CommentAnchor anchor)
    {
        if (comment.Parent is not null)
        {
            throw new InvalidOperationException(
                "Cannot anchor " + comment.DiagnosticName + ": it is a reply and is anchored with the comment it replies to. "
                + "Set the anchor of the top-level comment of the thread.");
        }

        if (anchor is SlideAnchor)
        {
            return;
        }

        if (comment.Storage == CommentStorage.Legacy)
        {
            throw new InvalidOperationException(
                "Cannot anchor " + comment.DiagnosticName + " to " + Describe(anchor) + ": it is stored as a legacy comment, "
                + "which can only be anchored to its slide. Only modern threaded comments can be anchored to a shape or a text range.");
        }

        switch (anchor)
        {
            case ShapeAnchor shape:
                ThrowIfShapeMissing(comment, anchor, shape.ShapeId, shape.CreationId);
                break;
            case TextRangeAnchor range:
                if (range.Start < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(anchor), range.Start, "The start of a text range anchor cannot be negative.");
                }

                if (range.Length < 0 || range.Length > int.MaxValue - range.Start)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(anchor), range.Length, "The length of a text range anchor cannot be negative and the range cannot end beyond the largest 32-bit integer.");
                }

                ThrowIfShapeMissing(comment, anchor, range.ShapeId, range.CreationId);
                break;
            case UnknownAnchor unknown:
                if (string.IsNullOrWhiteSpace(unknown.RawXml))
                {
                    throw new ArgumentException("An unknown anchor keeps the XML of the file, and its XML is empty.", nameof(anchor));
                }

                break;
            default:
                throw new ArgumentException("The anchor is not a comment anchor type of PowerSharp.", nameof(anchor));
        }
    }

    /// <summary>
    /// Retargets the comments of a slide whose shape was removed from its shape tree: every top-level comment anchored to
    /// <paramref name="removed"/> or, when it is a group, to a shape inside it becomes anchored to its slide, and one
    /// <c>PS0709</c> is reported for each (FR-DOM-168). Does nothing for a tree that is not the shape tree of a slide, and costs one
    /// check for a slide without comments.
    /// </summary>
    /// <param name="tree">The shape tree that held the shape, or <see langword="null"/> when the collection is not part of a tree.</param>
    /// <param name="removed">The shape that was removed, with its subtree.</param>
    internal static void OnShapeRemoved(ShapeTree? tree, Shape removed)
    {
        if (tree?.Parent is not Slide slide || slide.Comments.Count == 0)
        {
            return;
        }

        Dictionary<uint, Shape>? subtree = null;
        foreach (Comment comment in slide.Comments)
        {
            if (!TryGetShapeReference(comment.Anchor, out uint shapeId, out Guid? creationId))
            {
                continue;
            }

            subtree ??= IndexSubtree(removed);
            if (subtree.TryGetValue(shapeId, out Shape? shape) && CreationIdsAgree(creationId, shape.CreationId))
            {
                RetargetToSlide(comment);
            }
        }
    }

    /// <summary>
    /// Makes <paramref name="comment"/> anchored to its slide and reports <c>PS0709</c> to the diagnostics of the presentation's edits,
    /// if it has any. Nothing is checked: the caller knows that the element the anchor named is gone.
    /// </summary>
    /// <param name="comment">A modern top-level comment.</param>
    internal static void RetargetToSlide(Comment comment)
    {
        comment.MarkAnchorRetargeted();
        comment.ReplaceAnchor(new SlideAnchor());
        if (comment.Slide?.HomePresentation.EditDiagnostics is { } reporter)
        {
            reporter.Report(
                DiagnosticDescriptors.CommentAnchorRetargeted,
                deduplicationKey: "commentAnchorRetargeted:" + comment.RefNumber.ToString(CultureInfo.InvariantCulture),
                elementRef: "slide:" + comment.Slide.Id.ToString(CultureInfo.InvariantCulture) + "/comment:" + comment.RefNumber.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void ThrowIfShapeMissing(Comment comment, CommentAnchor anchor, uint shapeId, Guid? creationId)
    {
        Slide slide = comment.Slide ?? throw new InvalidOperationException(
            "Cannot anchor " + comment.DiagnosticName + " to a shape: the comment was removed from its slide, so there is no slide to look the shape up on.");
        Shape? shape = slide.Shapes.FindById(shapeId);
        if (shape is null)
        {
            throw new ArgumentException(
                "Cannot anchor " + comment.DiagnosticName + " to the shape with ID " + shapeId.ToString(CultureInfo.InvariantCulture)
                + ": the slide has no such shape. An anchor must refer to a shape of the comment's own slide (FR-DOM-167).",
                nameof(anchor));
        }

        if (!CreationIdsAgree(creationId, shape.CreationId))
        {
            throw new ArgumentException(
                "Cannot anchor " + comment.DiagnosticName + " to the shape with ID " + shapeId.ToString(CultureInfo.InvariantCulture)
                + ": the creation ID of the anchor is not the creation ID of that shape, so the anchor names another shape.",
                nameof(anchor));
        }
    }

    // Two creation IDs disagree only when both are known and differ: an anchor may omit it and a shape may have none.
    private static bool CreationIdsAgree(Guid? anchored, Guid? actual)
    {
        return anchored is null || actual is null || anchored == actual;
    }

    private static bool TryGetShapeReference(CommentAnchor anchor, out uint shapeId, out Guid? creationId)
    {
        switch (anchor)
        {
            case ShapeAnchor shape:
                shapeId = shape.ShapeId;
                creationId = shape.CreationId;
                return true;
            case TextRangeAnchor range:
                shapeId = range.ShapeId;
                creationId = range.CreationId;
                return true;
            default:
                shapeId = 0;
                creationId = null;
                return false;
        }
    }

    // The shape and every shape inside it by ID, without recursion so that the nesting depth does not touch the call stack. IDs are
    // unique in one tree, so a duplicate (a file the reader has not repaired) keeps the first.
    private static Dictionary<uint, Shape> IndexSubtree(Shape root)
    {
        var index = new Dictionary<uint, Shape>();
        var pending = new Stack<Shape>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            Shape shape = pending.Pop();
            _ = index.TryAdd(shape.Id, shape);
            if (shape is GroupShape group)
            {
                foreach (Shape child in group.Shapes)
                {
                    pending.Push(child);
                }
            }
        }

        return index;
    }

    private static string Describe(CommentAnchor anchor)
    {
        return anchor switch
        {
            ShapeAnchor => "a shape",
            TextRangeAnchor => "a text range",
            UnknownAnchor => "an unknown anchor",
            _ => "the slide",
        };
    }
}
