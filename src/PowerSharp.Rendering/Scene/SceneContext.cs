// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering;

/// <summary>The place of a part of an element, for example of a table cell, on its page.</summary>
/// <param name="Ref">The ref of the part.</param>
/// <param name="GeometryBounds">The box around the part, in the points of the space around its frame.</param>
public sealed record SubElementMetrics(ElementRef Ref, RectangleF GeometryBounds);

/// <summary>What a contributor gets for one frame (spec 24 section 6.10, FR-SCN-238). One thread uses it, and only during the call.</summary>
public sealed class SceneContext
{
    private readonly PageBuildState _page;

    private SceneContext(ElementContext element)
    {
        _page = element.Page;
        FrameTransform = element.Transform;
        FrameSize = element.Size;
        ElementRef = element.Ref;
    }

    /// <summary>Gets the matrix, in points, from the box of the frame to the space around the frame.</summary>
    public Matrix3x2 FrameTransform { get; }

    /// <summary>Gets the size of the box of the frame in points.</summary>
    public SizeF FrameSize { get; }

    /// <summary>Gets the canonical ref of the frame as text.</summary>
    public string ElementRef { get; }

    /// <summary>Gets the effective theme of the page, which also holds its color map. Colors are resolved with it.</summary>
    public EffectiveTheme Theme => _page.Colors.Theme;

    /// <summary>Gets the effective color map of the page.</summary>
    public ColorMap ColorMap => Theme.ColorMap;

    /// <summary>Gets the font provider of the session.</summary>
    public IFontProvider Fonts => _page.Snapshot.Fonts;

    /// <summary>Gets the options of the session.</summary>
    public RenderOptions Options => _page.Options;

    /// <summary>Gets the colors that the page is drawn in.</summary>
    public OutputColorMode ColorMode => _page.Options.ColorMode;

    /// <summary>Gets whether the page carries a logical structure.</summary>
    public StructureMode Structure => _page.Options.Structure;

    /// <summary>Gets the token that cancels the build.</summary>
    public CancellationToken CancellationToken => _page.CancellationToken;

    /// <summary>Records the place of a part of the frame. The metrics of the page collect it.</summary>
    /// <param name="element">The ref of the part.</param>
    /// <param name="bounds">The box around the part, in the points of the box of the frame.</param>
    public void ReportSubElement(ElementRef element, RectangleF bounds)
    {
        System.ArgumentNullException.ThrowIfNull(element);
        var a = Vector2.Transform(new Vector2(bounds.X, bounds.Y), FrameTransform);
        var b = Vector2.Transform(new Vector2(bounds.X + bounds.Width, bounds.Y), FrameTransform);
        var c = Vector2.Transform(new Vector2(bounds.X, bounds.Y + bounds.Height), FrameTransform);
        var d = Vector2.Transform(new Vector2(bounds.X + bounds.Width, bounds.Y + bounds.Height), FrameTransform);
        var min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        _page.SubElements.Add(new SubElementMetrics(element, new RectangleF(min.X, min.Y, max.X - min.X, max.Y - min.Y)));
    }

    /// <summary>
    /// Lets a renderer draw a frame: the builder is in the box of the frame, and every scope that the renderer leaves open is closed.
    /// <see langword="false"/> means that the renderer does not draw the frame.
    /// </summary>
    internal static bool Render(ElementContext element, IGraphicFrameRenderer renderer, GraphicFrame frame)
    {
        if (!renderer.CanRender(frame))
        {
            return false;
        }

        var context = new SceneContext(element);
        using var scope = EmissionScope.Open(element.Builder);
        element.Builder.PushTransform(context.FrameTransform);
        renderer.Render(frame, context, element.Builder);
        return true;
    }
}
