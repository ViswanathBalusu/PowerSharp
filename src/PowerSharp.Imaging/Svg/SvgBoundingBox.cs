// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Lays out a <c>text</c> element for the places where its glyphs act as geometry, a text child of a <c>clipPath</c> and the bounding box
/// of a text element (spec 14 section 6.9.8; the text engine of task T14.19.01 implements it).
/// </summary>
internal interface ISvgTextClipSource
{
    /// <summary>Lays out a <c>text</c> element as one glyph run in its user space.</summary>
    /// <param name="text">The <c>text</c> element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="context">The length context of the element.</param>
    /// <param name="run">The glyph run, with every <c>tspan</c> of the element folded in, in the user space of the <c>text</c> element.</param>
    /// <returns><see langword="true"/> when the text has glyphs to draw.</returns>
    bool TryCreateGlyphRun(SvgElement text, SvgStyle style, in SvgLengthContext context, [NotNullWhen(true)] out GlyphRun? run);

    /// <summary>Gets the bounding box of a <c>text</c> element, the union of its glyph cells.</summary>
    /// <param name="text">The <c>text</c> element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="context">The length context of the element.</param>
    /// <param name="bounds">The box in the user space of the element.</param>
    /// <returns><see langword="true"/> when the text has a box.</returns>
    bool TryGetBounds(SvgElement text, SvgStyle style, in SvgLengthContext context, out RectangleF bounds);
}

/// <summary>
/// Computes the object bounding box of an element (SVG 1.1 section 7.12, spec 14 section 6.9.8): the tight box of the fill geometry of the
/// element and its rendered descendants in the element's own user space, without stroke, markers, clipping, masking and filters. The units
/// <c>objectBoundingBox</c> of <c>clipPath</c> and <c>mask</c> refer to it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What counts.</b> Shapes contribute their geometry; <c>g</c>, <c>a</c> and the selected child of a <c>switch</c> the boxes of their
/// children under the children's transforms (the box is of the transformed geometry, not of the transformed box); <c>use</c> the box of its
/// target translated by its <c>x</c> and <c>y</c> (for a <c>symbol</c> or <c>svg</c> target its viewport rectangle); a nested <c>svg</c> its
/// viewport rectangle; <c>image</c> its <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c> rectangle; <c>text</c> the box that the
/// <see cref="ISvgTextClipSource"/> reports, and nothing when there is none. Elements with <c>display: none</c> or a failing conditional
/// attribute, and the elements that are not rendered by themselves (<c>defs</c>, <c>symbol</c>, <c>clipPath</c>, <c>mask</c>,
/// <c>marker</c>, paint servers), contribute nothing. <c>visibility</c> does not matter, as in browsers.
/// </para>
/// <para>
/// <b>Safety.</b> The walk recurses once per nesting level and is bounded by <c>MaxSvgDepth</c>; the elements it visits, <c>use</c>
/// instantiations included, count against a budget of <c>MaxSvgElements</c> for the whole interpretation, so that a <c>use</c> bomb
/// cannot make it exponential. A limit reports PS1416 once and the box is then unknown (<see langword="null"/>). A <c>use</c> that is
/// being instantiated is not instantiated again (a cycle contributes nothing). An instance belongs to one interpretation and is not safe
/// for concurrent use.
/// </para>
/// </remarks>
internal sealed class SvgBoundingBox
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly SvgDocument _document;
    private readonly Cascade _cascade;
    private readonly SvgLimits _limits;
    private readonly IReadOnlyList<string> _languages;
    private readonly ISvgTextClipSource? _text;
    private readonly HashSet<SvgElement> _activeUses = new(ReferenceEqualityComparer.Instance);
    private long _visited;

    /// <summary>Initializes the bounding-box computation of one interpretation.</summary>
    /// <param name="document">The document, whose <c>use</c> targets are looked up by <c>id</c>.</param>
    /// <param name="cascade">The cascade of the document.</param>
    /// <param name="limits">The limits and the reporter of PS1416.</param>
    /// <param name="languages">The system languages of <c>systemLanguage</c>.</param>
    /// <param name="text">The source of text boxes, or <see langword="null"/> while there is none.</param>
    internal SvgBoundingBox(SvgDocument document, Cascade cascade, SvgLimits limits, IReadOnlyList<string> languages, ISvgTextClipSource? text)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(languages);
        _document = document;
        _cascade = cascade;
        _limits = limits;
        _languages = languages;
        _text = text;
    }

    /// <summary>Computes the object bounding box of an element in its own user space.</summary>
    /// <param name="element">The element; its own <c>transform</c> is not part of the box.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="viewportWidth">The width that percentages refer to.</param>
    /// <param name="viewportHeight">The height that percentages refer to.</param>
    /// <returns>The box, or <see langword="null"/> when the element has no geometry or a limit stopped the walk.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and the limits are strict.</exception>
    internal RectangleF? Compute(SvgElement element, SvgStyle style, double viewportWidth, double viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        var box = new Box();
        Visit(element, style, viewportWidth, viewportHeight, Matrix3x2.Identity, 1, viaUse: false, ref box);
        return box.ToRectangle();
    }

    private static bool IsFinite(in Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    private static bool IsContributor(string name)
    {
        return name is "g" or "a" or "switch" or "svg" or "use" or "image" or "text" || SvgShapes.IsShape(name);
    }

    private void Visit(SvgElement element, SvgStyle style, double viewportWidth, double viewportHeight, Matrix3x2 toTop, int depth, bool viaUse, ref Box box)
    {
        if (!CountVisit() || depth > _limits.MaxDepth)
        {
            if (depth > _limits.MaxDepth)
            {
                _limits.Exceeded(SvgLimits.DepthId, _limits.MaxDepth, depth, s_location);
            }

            return;
        }

        var context = SvgLengthContext.ForElement(style, viewportWidth, viewportHeight);
        switch (element.Name)
        {
            case "g" or "a":
            case "symbol" when depth == 1:
                VisitChildren(element, style, viewportWidth, viewportHeight, toTop, depth, viaUse, ref box);
                break;
            case "switch":
                if (SvgSwitch.SelectChild(element, _languages) is { } selected)
                {
                    VisitChild(selected, style, viewportWidth, viewportHeight, toTop, depth, viaUse, ref box);
                }

                break;
            case "svg":
                {
                    var viewport = SvgViewport.ForNestedSvg(element, style, context);
                    if (viewport.IsRenderable)
                    {
                        box.Include(viewport.Bounds, toTop);
                    }

                    break;
                }

            case "use":
                VisitUse(element, style, context, toTop, depth, ref box);
                break;
            case "image":
                {
                    double width = context.Resolve(element.GetAttribute("width"), SvgLengthAxis.X, 0.0);
                    double height = context.Resolve(element.GetAttribute("height"), SvgLengthAxis.Y, 0.0);
                    if (width > 0.0 && height > 0.0)
                    {
                        double x = context.Resolve(element.GetAttribute("x"), SvgLengthAxis.X, 0.0);
                        double y = context.Resolve(element.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
                        box.Include(new RectangleF((float)x, (float)y, (float)width, (float)height), toTop);
                    }

                    break;
                }

            case "text":
                if (_text is not null && _text.TryGetBounds(element, style, context, out RectangleF textBounds))
                {
                    box.Include(textBounds, toTop);
                }

                break;
            default:
                if (SvgShapes.IsShape(element.Name) && SvgShapes.CreatePath(element, context) is { } path)
                {
                    box.Include(path, toTop);
                }

                break;
        }
    }

    private void VisitChildren(SvgElement element, SvgStyle style, double viewportWidth, double viewportHeight, Matrix3x2 toTop, int depth, bool viaUse, ref Box box)
    {
        foreach (SvgNode node in element.Nodes)
        {
            if (node is SvgElement child && IsContributor(child.Name))
            {
                VisitChild(child, style, viewportWidth, viewportHeight, toTop, depth, viaUse, ref box);
            }
        }
    }

    // A child under the transform of its own transform attribute; display none, a failing condition and a singular transform leave it out.
    private void VisitChild(SvgElement child, SvgStyle parentStyle, double viewportWidth, double viewportHeight, Matrix3x2 parentToTop, int depth, bool viaUse, ref Box box)
    {
        if (!IsContributor(child.Name))
        {
            return;
        }

        SvgStyle style = viaUse ? _cascade.ComputeStyle(child, parentStyle) : _cascade.GetStyle(child);
        if (SvgPainter.IsDisplayNone(style) || !SvgSwitch.IsConditionTrue(child, _languages))
        {
            return;
        }

        var context = SvgLengthContext.ForElement(style, viewportWidth, viewportHeight);
        if (!SvgTransformList.TryGetElementTransform(child, style, context, out Matrix3x2 transform))
        {
            transform = Matrix3x2.Identity;
        }

        Matrix3x2 toTop = transform * parentToTop;
        if (!IsFinite(toTop) || !IsInvertible(transform))
        {
            return;
        }

        Visit(child, style, viewportWidth, viewportHeight, toTop, depth + 1, viaUse, ref box);
    }

    private void VisitUse(SvgElement use, SvgStyle style, in SvgLengthContext context, Matrix3x2 useToTop, int depth, ref Box box)
    {
        string href = use.GetAttribute(SvgNames.Href)?.Trim() ?? string.Empty;
        if (href.Length < 2 || href[0] != '#')
        {
            return;
        }

        string id = href.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(href[1..]) : href[1..];
        if (_document.GetElementById(id) is not { } target || !SvgUseExpander.IsInstantiable(target.Name) || !_activeUses.Add(use))
        {
            return;
        }

        try
        {
            if (IsContainedIn(use, target) || _activeUses.Contains(target))
            {
                return;
            }

            SvgStyle targetStyle = _cascade.ComputeStyle(target, style);
            double x = context.Resolve(use.GetAttribute("x"), SvgLengthAxis.X, 0.0);
            double y = context.Resolve(use.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
            var translation = new Matrix3x2(1f, 0f, 0f, 1f, (float)x, (float)y);
            if (target.Name is "symbol" or "svg")
            {
                var targetContext = SvgLengthContext.ForElement(targetStyle, context.ViewportWidth, context.ViewportHeight);
                double width = ResolveSize(use, target, "width", targetContext, SvgLengthAxis.X, context.ViewportWidth);
                double height = ResolveSize(use, target, "height", targetContext, SvgLengthAxis.Y, context.ViewportHeight);
                if (width > 0.0 && height > 0.0)
                {
                    double originX = target.Name == "svg" ? targetContext.Resolve(target.GetAttribute("x"), SvgLengthAxis.X, 0.0) : 0.0;
                    double originY = target.Name == "svg" ? targetContext.Resolve(target.GetAttribute("y"), SvgLengthAxis.Y, 0.0) : 0.0;
                    box.Include(new RectangleF((float)originX, (float)originY, (float)width, (float)height), translation * useToTop);
                }

                return;
            }

            if (!IsContributor(target.Name) || SvgPainter.IsDisplayNone(targetStyle) || !SvgSwitch.IsConditionTrue(target, _languages))
            {
                return;
            }

            var targetBoxContext = SvgLengthContext.ForElement(targetStyle, context.ViewportWidth, context.ViewportHeight);
            if (!SvgTransformList.TryGetElementTransform(target, targetStyle, targetBoxContext, out Matrix3x2 targetTransform))
            {
                targetTransform = Matrix3x2.Identity;
            }

            Matrix3x2 targetToTop = targetTransform * translation * useToTop;
            if (IsFinite(targetToTop) && IsInvertible(targetTransform))
            {
                Visit(target, targetStyle, context.ViewportWidth, context.ViewportHeight, targetToTop, depth + 1, viaUse: true, ref box);
            }
        }
        finally
        {
            _activeUses.Remove(use);
        }
    }

    private static double ResolveSize(SvgElement use, SvgElement target, string name, in SvgLengthContext context, SvgLengthAxis axis, double fallback)
    {
        if (use.GetAttribute(name) is { } own && SvgLength.TryParse(own, out SvgLength length))
        {
            return context.Resolve(length, axis);
        }

        return context.Resolve(target.GetAttribute(name), axis, fallback);
    }

    // The target contains the use element: instantiating it would instantiate the use again.
    private static bool IsContainedIn(SvgElement use, SvgElement target)
    {
        for (SvgElement? element = use; element is not null; element = element.Parent)
        {
            if (ReferenceEquals(element, target))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInvertible(in Matrix3x2 matrix)
    {
        double determinant = ((double)matrix.M11 * matrix.M22) - ((double)matrix.M12 * matrix.M21);
        return determinant != 0.0 && double.IsFinite(determinant);
    }

    // The budget of elements that the walks of one interpretation may visit together.
    private bool CountVisit()
    {
        if (_visited > _limits.MaxElements)
        {
            return false;
        }

        _visited++;
        if (_visited > _limits.MaxElements)
        {
            _limits.Exceeded(LimitIds.MaxSvgElements, _limits.MaxElements, _visited, s_location);
            return false;
        }

        return true;
    }

    /// <summary>The box under construction, in double precision.</summary>
    private struct Box
    {
        private double _left;
        private double _top;
        private double _right;
        private double _bottom;
        private bool _any;

        internal void Include(Path path, in Matrix3x2 matrix)
        {
            try
            {
                RectangleF bounds = PathBounds.Compute(path, matrix);
                Add(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
            }
            catch (ArgumentException)
            {
                // The transform maps the path outside the range of single precision: it contributes nothing.
            }
        }

        internal void Include(RectangleF rectangle, in Matrix3x2 matrix)
        {
            if (!rectangle.IsFinite)
            {
                return;
            }

            Span<Vector2> corners =
            [
                Vector2.Transform(new Vector2(rectangle.Left, rectangle.Top), matrix),
                Vector2.Transform(new Vector2(rectangle.Right, rectangle.Top), matrix),
                Vector2.Transform(new Vector2(rectangle.Right, rectangle.Bottom), matrix),
                Vector2.Transform(new Vector2(rectangle.Left, rectangle.Bottom), matrix),
            ];
            foreach (Vector2 corner in corners)
            {
                Add(corner.X, corner.Y, corner.X, corner.Y);
            }
        }

        internal readonly RectangleF? ToRectangle()
        {
            if (!_any)
            {
                return null;
            }

            var rectangle = new RectangleF((float)_left, (float)_top, (float)(_right - _left), (float)(_bottom - _top));
            return rectangle.IsFinite ? rectangle : null;
        }

        private void Add(double left, double top, double right, double bottom)
        {
            if (!double.IsFinite(left) || !double.IsFinite(top) || !double.IsFinite(right) || !double.IsFinite(bottom))
            {
                return;
            }

            if (!_any)
            {
                _left = left;
                _top = top;
                _right = right;
                _bottom = bottom;
                _any = true;
                return;
            }

            _left = Math.Min(_left, left);
            _top = Math.Min(_top, top);
            _right = Math.Max(_right, right);
            _bottom = Math.Max(_bottom, bottom);
        }
    }
}
