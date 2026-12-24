// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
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

    private SceneContext(ElementContext element, MathSceneInput equation)
        : this(element)
    {
        Equation = equation;
        FrameTransform = equation.Line.ToPage;
        FrameSize = new SizeF(equation.Box.Width, equation.Box.Height);
    }

    internal SceneContext(ElementContext element)
    {
        _page = element.Page;
        FrameTransform = element.Transform;
        FrameSize = element.Size;
        ElementRef = element.Ref;
        Structure = element.Structure == ElementStructure.None ? StructureMode.None : element.Page.Options.Structure;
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

    /// <summary>
    /// Gets whether the content is a part of the logical structure of the page. It is <see cref="StructureMode.None"/> for content of layouts and masters and
    /// for decorative content also on a tagged page: such content is an artifact, in which no structure tag may begin.
    /// </summary>
    public StructureMode Structure { get; }

    /// <summary>Gets the token that cancels the build.</summary>
    public CancellationToken CancellationToken => _page.CancellationToken;

    /// <summary>Gets the layout of the equation being drawn, for the renderer of the library; <see langword="null"/> for other content.</summary>
    internal MathSceneInput? Equation { get; }

    /// <summary>
    /// Draws an equation. The space of the builder is already that of the equation. The renderer of the library draws into the page itself; any other is
    /// kept apart, see <see cref="ContributorIsolation"/>.
    /// </summary>
    /// <param name="element">The shape.</param>
    /// <param name="renderer">The renderer.</param>
    /// <param name="item">The equation.</param>
    /// <param name="equation">Its layout.</param>
    /// <returns><see langword="false"/> when the renderer did not draw the equation, which was reported.</returns>
    internal static bool Render(ElementContext element, IInlineMathRenderer renderer, MathItem item, MathSceneInput equation)
    {
        var context = new SceneContext(element, equation);
        if (renderer is MathInlineRenderer)
        {
            using var scope = EmissionScope.Open(element.Builder);
            renderer.Render(item.Content, context, element.Builder);
            return true;
        }

        return ContributorIsolation.TryRender(element, "math", () => renderer.CanRender(item.Content), builder => renderer.Render(item.Content, context, builder), Matrix3x2.Identity, effects: null);
    }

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
    /// Lets a renderer draw a frame in the box of the frame; see <see cref="ContributorIsolation"/>.
    /// <see langword="false"/> means that the renderer did not draw the frame.
    /// </summary>
    internal static bool Render(ElementContext element, IGraphicFrameRenderer renderer, GraphicFrame frame)
    {
        return ContributorIsolation.TryRender(element, "frame", () => renderer.CanRender(frame), (context, builder) => renderer.Render(frame, context, builder), effects: null);
    }
}
