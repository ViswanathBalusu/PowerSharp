// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws the numbers of the comments where they are anchored on the slide, above all of its content (FR-SCN-304). They are drawn for each page and
/// never are in the lists that pages share.
/// </summary>
internal sealed class CommentMarkerEmitter : IPageStage
{
    public void Run(PageBuildState page)
    {
        if (CommentsAreaLayout.Find(page.Snapshot, page.Request.Page) is not { Options: { MarkersOnSlide: true } options }
            || page.Request.Slide is not { } slide
            || page.Budget.IsCommandBudgetSpent()
            || CommentCollector.Collect(slide, options) is not { Count: > 0 } entries)
        {
            return;
        }

        // On a notes page the anchors are on the picture of the slide; the markers keep their size.
        Matrix3x2? toPage = page.Request.Page.Kind == ScenePageKind.NotesPage ? page.SlideImageTransform : Matrix3x2.Identity;
        if (toPage is not { } transform)
        {
            return;
        }

        using BuilderScope artifact = page.Builder.Artifact(ArtifactKind.Layout);
        var painter = new CommentTextPainter(page);
        foreach (CommentEntry entry in entries)
        {
            painter.DrawBadge(entry.Number, Vector2.Transform(GetCenter(entry.Comment), transform));
        }
    }

    /// <summary>Gets the anchor of a comment in points. One without a position is at the corner of the slide.</summary>
    internal static Vector2 GetCenter(Comment comment)
    {
        Point2D position = comment.Position ?? new Point2D(Length.Zero, Length.Zero);
        return new Vector2((float)position.X.ToPoints(), (float)position.Y.ToPoints());
    }
}
