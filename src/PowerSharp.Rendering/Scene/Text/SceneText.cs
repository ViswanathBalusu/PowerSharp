// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>A text body that a page shows, kept for scene metrics and links.</summary>
/// <param name="Ref">The canonical ref of the shape.</param>
/// <param name="Layout">Its layout; every body is laid out once for a page.</param>
/// <param name="Transform">The matrix from the frame of the layout to the space of the shape matrix.</param>
/// <param name="Available">The place that the text may take, in the frame of the layout.</param>
/// <param name="Links">The hyperlinks.</param>
internal sealed record SceneText(string Ref, TextLayout Layout, Matrix3x2 Transform, RectangleF Available, IReadOnlyList<TextLinkArea> Links)
{
    private readonly TextBody? _body;
    private readonly ISceneTextSource? _source;

    internal SceneText(string reference, TextBody body, TextLayout layout, Matrix3x2 transform, RectangleF available, IReadOnlyList<TextLinkArea> links)
        : this(reference, layout, transform, available, links)
    {
        _body = body;
    }

    /// <summary>Initializes a text whose body is made when it is asked for.</summary>
    internal SceneText(string reference, ISceneTextSource body, TextLayout layout, Matrix3x2 transform, RectangleF available, IReadOnlyList<TextLinkArea> links)
        : this(reference, layout, transform, available, links)
    {
        _source = body;
    }

    /// <summary>Gets the text.</summary>
    internal TextBody Body => _body ?? _source!.GetBody();

    /// <summary>Gets the lines that are shown, or <see langword="null"/> for all: a page can have a part of a text.</summary>
    internal LineRange? Lines { get; init; }

    /// <summary>Gets what draws the outlines of the text in 3D, or <see langword="null"/> for flat text.</summary>
    internal Text3DApproximator? ThreeD { get; init; }

    /// <summary>Gets what the cameras of the shape and of its text make of the place of the text, see <see cref="ElementContext.Projection"/>.</summary>
    internal Matrix3x2? Projection { get; init; }

    /// <summary>Gets the text as the camera of its shape sees it, which is around everything that the shape draws.</summary>
    internal SceneText SeenIn(ElementContext element)
    {
        return element.Projection is { } view ? this with { Projection = Projection is { } own ? own * view : view } : this;
    }

    /// <summary>Gets the frame of a line, with outlines in 3D drawn with each part of it.</summary>
    internal TextLineFrame GetFrame(ElementContext element, int line, bool isStacked)
    {
        return TextLineFrame.Of(element, Layout, line, Transform) with { IsStacked = isStacked, IsInvisible = ThreeD is not null || element.IsTextInvisible, ThreeD = element.IsTextInvisible ? null : ThreeD };
    }
}

/// <summary>Makes the body of a text that is laid out without one.</summary>
internal interface ISceneTextSource
{
    /// <summary>Gets the body, the same one each time, also for threads that ask at the same time.</summary>
    TextBody GetBody();
}

/// <summary>Neighboring lines of a layout.</summary>
/// <param name="First">The index of the first.</param>
/// <param name="Count">Their number.</param>
internal readonly record struct LineRange(int First, int Count)
{
    internal bool Contains(int line)
    {
        return line >= First && line < First + Count;
    }
}

/// <summary>Where a hyperlink of a text is (FR-SCN-147).</summary>
/// <param name="Hyperlink">The hyperlink that a click follows.</param>
/// <param name="Paragraph">The index of the paragraph.</param>
/// <param name="Start">Where the linked text starts in the paragraph, as the layout counts.</param>
/// <param name="Length">Its length.</param>
/// <param name="Rectangles">The line boxes of the text, in the frame of the layout.</param>
internal sealed record TextLinkArea(Hyperlink Hyperlink, int Paragraph, int Start, int Length, IReadOnlyList<RectangleF> Rectangles)
{
    /// <summary>Gets the boxes of the linked text on a line.</summary>
    internal IReadOnlyList<RectangleF> GetRectangles(TextLayout layout, int line)
    {
        LayoutLine own = layout.Lines[line];
        int from = Math.Max(Start, own.Start);
        int to = Math.Min(Start + Length, own.Start + own.Length);
        return own.ParagraphIndex == Paragraph && to > from ? layout.GetRangeRectangles(Paragraph, from, to - from) : [];
    }
}
