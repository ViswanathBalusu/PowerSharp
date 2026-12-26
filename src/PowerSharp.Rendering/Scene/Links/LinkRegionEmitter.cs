// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Marks the outline of a shape with a click action as a link (FR-SCN-400, spec 24 section 6.16).</summary>
/// <remarks>A link draws nothing. That of a group comes before its children, so that their own links lie above it.</remarks>
internal sealed class LinkRegionEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        PageBuildState page = element.Page;
        if (!page.Options.EmitLinks || element.Shape.ClickAction is not { } click || LinkTargetMapper.Resolve(click, page, element.Ref) is not { } target)
        {
            return;
        }

        SizeF size = element.Size;
        Path region = element.Shape is GroupShape ? Path.Empty : element.Outline.Whole;
        using BuilderScope scope = page.Builder.Transform(element.Transform);
        Emit(page.Builder, region.IsEmpty ? GetPath([new RectangleF(0, 0, size.Width, size.Height)]) : region, target);
    }

    internal static void Emit(DisplayListBuilder builder, Path region, LinkTarget target)
    {
        PathId path = builder.AddPath(region);
        builder.Link(path, builder.AddLink(target));
    }

    /// <summary>Gets a path with a subpath for each rectangle.</summary>
    internal static Path GetPath(IEnumerable<RectangleF> rectangles)
    {
        var builder = new PathBuilder();
        foreach (RectangleF box in rectangles)
        {
            _ = builder.MoveTo(new(box.Left, box.Top)).LineTo(new(box.Right, box.Top)).LineTo(new(box.Right, box.Bottom)).LineTo(new(box.Left, box.Bottom)).Close();
        }

        return builder.ToPath();
    }
}

/// <summary>Marks the linked text of a body line by line (FR-SCN-147, FR-SCN-400): each hyperlink has one region on a line.</summary>
/// <remarks>The regions of one hyperlink share one <see cref="LinkTarget"/> object, which tells them from those of another hyperlink with an equal target.</remarks>
internal sealed class TextLinkEmitter
{
    private readonly DisplayListBuilder _builder;
    private readonly SceneText _text;
    private readonly List<(TextLinkArea Area, LinkTarget Target)>? _links;

    /// <summary>Finds the targets of the hyperlinks of a text and reports those that are dropped.</summary>
    internal TextLinkEmitter(PageBuildState page, SceneText text)
    {
        _builder = page.Builder;
        _text = text;
        if (!page.Options.EmitLinks)
        {
            return;
        }

        foreach (TextLinkArea area in text.Links)
        {
            if (LinkTargetMapper.Resolve(area.Hyperlink, page, text.Ref) is { } target)
            {
                (_links ??= []).Add((area, target));
            }
        }
    }

    /// <summary>Gets a value that tells whether the text has a link.</summary>
    internal bool HasLinks => _links is not null;

    /// <summary>Marks the links on a line. The space of the layout is current.</summary>
    /// <param name="line">The index of the line.</param>
    internal void Emit(int line)
    {
        foreach ((TextLinkArea area, LinkTarget target) in _links ?? [])
        {
            if (area.GetRectangles(_text.Layout, line) is { Count: > 0 } rectangles)
            {
                LinkRegionEmitter.Emit(_builder, LinkRegionEmitter.GetPath(rectangles), target);
            }
        }
    }

    /// <summary>Marks the link on a part of a line; a hyperlink always has whole runs. The space of the layout is current.</summary>
    internal void Emit(TextSegment segment)
    {
        LayoutLine line = _text.Layout.Lines[segment.Line];
        foreach ((TextLinkArea area, LinkTarget target) in _links ?? [])
        {
            if (area.Paragraph == line.ParagraphIndex && segment.Unit.Start >= area.Start && segment.Unit.Start < area.Start + area.Length && segment.Right > segment.Left)
            {
                LinkRegionEmitter.Emit(_builder, LinkRegionEmitter.GetPath([RectangleF.FromEdges(segment.Left, line.Bounds.Top, segment.Right, line.Bounds.Bottom)]), target);
            }
        }
    }
}
