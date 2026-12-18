// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Svg;

/// <summary>The kind of scope that clipping and masking opened on a builder, so that the interpreter closes them in the reverse order.</summary>
internal enum SvgScopeKind : byte
{
    /// <summary>A <c>PushClip</c> or <c>PushClipGlyphs</c> scope, closed by <c>PopClip</c>.</summary>
    Clip,

    /// <summary>A <c>PushLayer</c> scope, closed by <c>PopLayer</c>.</summary>
    Layer,
}

/// <summary>The scopes that clipping and masking opened for one element, in the order they were opened.</summary>
internal sealed class SvgScopeList
{
    private readonly List<SvgScopeKind> _kinds = [];

    /// <summary>Gets the number of scopes.</summary>
    internal int Count => _kinds.Count;

    /// <summary>Gets the kind of a scope.</summary>
    /// <param name="index">The position, 0 for the first scope that was opened.</param>
    internal SvgScopeKind this[int index] => _kinds[index];

    /// <summary>Records that a scope was opened.</summary>
    /// <param name="kind">The kind of the scope.</param>
    internal void Add(SvgScopeKind kind)
    {
        _kinds.Add(kind);
    }

    /// <summary>Forgets the scopes without closing them, after the interpreter took them over.</summary>
    internal void Clear()
    {
        _kinds.Clear();
    }

    /// <summary>Closes the scopes in the reverse order and forgets them.</summary>
    /// <param name="builder">The builder that they were opened on.</param>
    internal void CloseAll(DisplayListBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        for (int i = _kinds.Count - 1; i >= 0; i--)
        {
            if (_kinds[i] == SvgScopeKind.Layer)
            {
                builder.PopLayer();
            }
            else
            {
                builder.PopClip();
            }
        }

        _kinds.Clear();
    }
}

/// <summary>
/// Bounds how deeply the sub-lists of soft masks nest inside each other (a mask whose content uses a mask, a clip path that falls back
/// to a mask inside a mask), so that interpretation stays below the nesting limit of the display list and recursion stays shallow
/// (spec 14 section 6.9.11). Exceeding the bound reports PS1416.
/// </summary>
internal sealed class SvgNesting
{
    /// <summary>The deepest nesting of mask sub-lists; the display list allows 32 levels of sub-lists, and patterns need room too.</summary>
    internal const int Max = 16;

    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly SvgLimits _limits;
    private int _level;

    /// <summary>Initializes the counter of one interpretation.</summary>
    /// <param name="limits">The limits that report PS1416.</param>
    internal SvgNesting(SvgLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        _limits = limits;
    }

    /// <summary>Gets the nesting of the mask sub-list that is being built now; 0 outside any.</summary>
    internal int Level => _level;

    /// <summary>Enters one more level.</summary>
    /// <returns><see langword="false"/> when the bound is reached (PS1416 was reported and the caller drops the content).</returns>
    internal bool TryEnter()
    {
        if (_level >= Max)
        {
            _limits.Exceeded(SvgLimits.DepthId, Max, (long)_level + 1, s_location);
            return false;
        }

        _level++;
        return true;
    }

    /// <summary>Leaves the level that <see cref="TryEnter"/> entered.</summary>
    internal void Leave()
    {
        _level--;
    }
}

/// <summary>What a <c>clip-path</c> value or a <c>mask</c> value is (CSS Masking 1, spec 14 section 6.9.8).</summary>
internal enum SvgReferenceKind : byte
{
    /// <summary>The value is <c>none</c>, or empty.</summary>
    None,

    /// <summary>The value is <c>url(#id)</c>, optionally followed by a geometry-box keyword.</summary>
    Url,

    /// <summary>The value is something else: a basic shape, an image, an external reference. It is ignored with PS1410.</summary>
    Unsupported,
}

/// <summary>Reads the <c>url(#id)</c> values of <c>clip-path</c> and <c>mask</c>.</summary>
internal static class SvgReferences
{
    /// <summary>Parses a <c>clip-path</c> or <c>mask</c> value.</summary>
    /// <param name="value">The value as the cascade stores it.</param>
    /// <param name="id">For <see cref="SvgReferenceKind.Url"/> the identifier without <c>#</c>, percent-decoded; empty otherwise.</param>
    /// <returns>The kind of the value.</returns>
    internal static SvgReferenceKind Parse(string value, out string id)
    {
        ArgumentNullException.ThrowIfNull(value);
        id = string.Empty;
        ReadOnlySpan<char> text = value.AsSpan().Trim();
        if (text.IsEmpty || text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return SvgReferenceKind.None;
        }

        if (!text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            return SvgReferenceKind.Unsupported;
        }

        int close = text.IndexOf(')');
        if (close < 0)
        {
            return SvgReferenceKind.Unsupported;
        }

        ReadOnlySpan<char> inner = text[4..close].Trim();
        if (inner.Length >= 2 && (inner[0] == '"' || inner[0] == '\'') && inner[^1] == inner[0])
        {
            inner = inner[1..^1].Trim();
        }

        if (inner.Length < 2 || inner[0] != '#')
        {
            return SvgReferenceKind.Unsupported;
        }

        // A geometry-box keyword may follow a clip-path reference; it changes nothing for SVG elements without a CSS box.
        ReadOnlySpan<char> rest = text[(close + 1)..].Trim();
        if (!rest.IsEmpty && !IsGeometryBox(rest))
        {
            return SvgReferenceKind.Unsupported;
        }

        string name = inner[1..].ToString();
        id = name.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(name) : name;
        return SvgReferenceKind.Url;
    }

    private static bool IsGeometryBox(ReadOnlySpan<char> text)
    {
        return text.Equals("fill-box", StringComparison.OrdinalIgnoreCase)
            || text.Equals("stroke-box", StringComparison.OrdinalIgnoreCase)
            || text.Equals("view-box", StringComparison.OrdinalIgnoreCase)
            || text.Equals("border-box", StringComparison.OrdinalIgnoreCase)
            || text.Equals("padding-box", StringComparison.OrdinalIgnoreCase)
            || text.Equals("content-box", StringComparison.OrdinalIgnoreCase)
            || text.Equals("margin-box", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>How a clip path is applied (<see cref="SvgClipPlan.Kind"/>).</summary>
internal enum SvgClipKind : byte
{
    /// <summary>The clip path covers nothing: the clipped element is not rendered.</summary>
    Empty,

    /// <summary>One <c>PushClip</c> with a path and a fill rule.</summary>
    Path,

    /// <summary>One <c>PushClipGlyphs</c>.</summary>
    Glyphs,

    /// <summary>A layer whose soft mask is the union of the children, for the combinations that have no path equivalent.</summary>
    Mask,
}

/// <summary>One geometric child of a <c>clipPath</c> in the space of the clipped element: a path or a glyph run, its clip rule and its own clip paths.</summary>
internal sealed class SvgClipItem
{
    /// <summary>Initializes an item.</summary>
    /// <param name="geometry">The geometry, already transformed to the space of the clipped element, or <see langword="null"/> for a glyph run.</param>
    /// <param name="rule">The <c>clip-rule</c> of the child.</param>
    /// <param name="run">The glyph run of a <c>text</c> child, or <see langword="null"/>.</param>
    /// <param name="runTransform">The transform from the space of the glyph run to the space of the clipped element.</param>
    /// <param name="childClips">The plans of the <c>clip-path</c> properties of the child, which intersect it.</param>
    /// <param name="antialias">Whether the clip edge is antialiased, <see langword="false"/> for <c>shape-rendering: crispEdges</c> (FR-IMG-527).</param>
    internal SvgClipItem(Path? geometry, FillRule rule, GlyphRun? run, Matrix3x2 runTransform, IReadOnlyList<SvgClipPlan> childClips, bool antialias = true)
    {
        Antialias = antialias;
        Geometry = geometry;
        Rule = rule;
        Run = run;
        RunTransform = runTransform;
        ChildClips = childClips;
    }

    /// <summary>Gets the geometry in the space of the clipped element; <see langword="null"/> for a glyph run.</summary>
    internal Path? Geometry { get; }

    /// <summary>Gets the <c>clip-rule</c> of the child.</summary>
    internal FillRule Rule { get; }

    /// <summary>Gets the glyph run of a <c>text</c> child; <see langword="null"/> for a path.</summary>
    internal GlyphRun? Run { get; }

    /// <summary>Gets the transform from the space of <see cref="Run"/> to the space of the clipped element.</summary>
    internal Matrix3x2 RunTransform { get; }

    /// <summary>Gets the plans of the child's own <c>clip-path</c> properties, which intersect the child.</summary>
    internal IReadOnlyList<SvgClipPlan> ChildClips { get; }

    /// <summary>Gets whether the clip edge of the child is antialiased.</summary>
    internal bool Antialias { get; }
}

/// <summary>
/// A clip path ready to be applied to an element (spec 14 section 6.9.8): the geometry of its children in the space of the clipped
/// element, reduced to one clip path or glyph clip where that is exact, and the clip paths that intersect it. A plan does not depend
/// on the builder, so plans of clip paths in user space are cached.
/// </summary>
internal sealed class SvgClipPlan
{
    private static readonly IReadOnlyList<SvgClipPlan> s_none = [];

    private SvgClipPlan(SvgClipKind kind, Path? geometry, FillRule rule, GlyphRun? run, IReadOnlyList<SvgClipItem> items, IReadOnlyList<SvgClipPlan> intersections, bool antialias = true)
    {
        Antialias = antialias;
        Kind = kind;
        Geometry = geometry;
        Rule = rule;
        Run = run;
        Items = items;
        Intersections = intersections;
    }

    /// <summary>Gets the plan of a clip path that covers nothing.</summary>
    internal static SvgClipPlan Empty { get; } = new(SvgClipKind.Empty, null, FillRule.NonZero, null, [], s_none);

    /// <summary>Gets how the plan is applied.</summary>
    internal SvgClipKind Kind { get; }

    /// <summary>Gets the clip path of a <see cref="SvgClipKind.Path"/> plan.</summary>
    internal Path? Geometry { get; }

    /// <summary>Gets the fill rule of a <see cref="SvgClipKind.Path"/> plan.</summary>
    internal FillRule Rule { get; }

    /// <summary>Gets whether the clip edge of a <see cref="SvgClipKind.Path"/> plan is antialiased; <see langword="false"/> when every child asked for <c>shape-rendering: crispEdges</c> (FR-IMG-527).</summary>
    internal bool Antialias { get; }

    /// <summary>Gets the glyph run of a <see cref="SvgClipKind.Glyphs"/> plan.</summary>
    internal GlyphRun? Run { get; }

    /// <summary>Gets the children of a <see cref="SvgClipKind.Mask"/> plan.</summary>
    internal IReadOnlyList<SvgClipItem> Items { get; }

    /// <summary>Gets the plans that intersect this one: the <c>clip-path</c> of the <c>clipPath</c> element and, for a single child, the <c>clip-path</c> of that child.</summary>
    internal IReadOnlyList<SvgClipPlan> Intersections { get; }

    /// <summary>Creates a plan of one path.</summary>
    /// <param name="geometry">The path.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="intersections">The plans that intersect it.</param>
    /// <param name="antialias">Whether the clip edge is antialiased.</param>
    /// <returns>The plan.</returns>
    internal static SvgClipPlan ForPath(Path geometry, FillRule rule, IReadOnlyList<SvgClipPlan> intersections, bool antialias = true)
    {
        return new SvgClipPlan(SvgClipKind.Path, geometry, rule, null, [], intersections, antialias);
    }

    /// <summary>Creates a plan of one glyph run.</summary>
    /// <param name="run">The glyph run.</param>
    /// <param name="intersections">The plans that intersect it.</param>
    /// <returns>The plan.</returns>
    internal static SvgClipPlan ForGlyphs(GlyphRun run, IReadOnlyList<SvgClipPlan> intersections)
    {
        return new SvgClipPlan(SvgClipKind.Glyphs, null, FillRule.NonZero, run, [], intersections);
    }

    /// <summary>Creates a plan that renders the children into a soft mask.</summary>
    /// <param name="items">The children.</param>
    /// <param name="intersections">The plans that intersect it.</param>
    /// <returns>The plan.</returns>
    internal static SvgClipPlan ForMask(IReadOnlyList<SvgClipItem> items, IReadOnlyList<SvgClipPlan> intersections)
    {
        return new SvgClipPlan(SvgClipKind.Mask, null, FillRule.NonZero, null, items, intersections);
    }
}

/// <summary>Where a clip path applies: the box that its units refer to, the viewport for percentages, the matrix to the output space and the nesting.</summary>
/// <param name="Bounds">Gets the object bounding box of the clipped element in its user space, computed when first asked; <see langword="null"/> result when it has none.</param>
/// <param name="ViewportWidth">The width that percentages refer to.</param>
/// <param name="ViewportHeight">The height that percentages refer to.</param>
/// <param name="Matrix">The transform from the user space of the clipped element to the space the plan is built in.</param>
/// <param name="Level">The nesting of clip paths inside clip paths.</param>
internal readonly record struct SvgClipSpace(Func<RectangleF?> Bounds, double ViewportWidth, double ViewportHeight, Matrix3x2 Matrix, int Level);

/// <summary>
/// Resolves <c>clipPath</c> elements and applies them (spec 14 section 6.9.8, FR-IMG-513): <c>clipPathUnits</c>, <c>clip-rule</c>, the
/// transforms of the children and of the <c>clipPath</c>, <c>use</c> children, nested <c>clip-path</c> properties and text children.
/// </summary>
/// <remarks>
/// <para>
/// <b>Geometry.</b> A clip path is the union of its children's geometry, each filled with its own <c>clip-rule</c>, intersected with
/// the clip path's own <c>clip-path</c>. The children are <c>rect</c>, <c>circle</c>, <c>ellipse</c>, <c>line</c>, <c>polyline</c>,
/// <c>polygon</c>, <c>path</c>, <c>text</c> and <c>use</c> elements that reference one shape or text element (not a group); other
/// children, children with <c>display: none</c> or <c>visibility: hidden</c> or a failing conditional attribute, and a <c>use</c> of
/// anything else, contribute nothing. The transform of a child, the units transform and the <c>transform</c> of the <c>clipPath</c> map
/// the child into the user space of the clipped element: a point goes through the transform of the child, then the box transform
/// [w, 0, 0, h, x, y] for <c>objectBoundingBox</c> units, then the <c>transform</c> of the <c>clipPath</c>. A child with a transform that
/// cannot be inverted is not drawn. With <c>objectBoundingBox</c> units and a box without width or height, or a <c>clipPath</c> whose
/// transform cannot be inverted, nothing is inside the clip.
/// </para>
/// <para>
/// <b>Mapping to the display list.</b> One geometric child becomes one <c>PushClip</c>. Several become one <c>PushClip</c> path
/// when they are all axis-aligned rectangles (their union under the nonzero rule, each normalized to the same direction), or when their
/// bounding boxes are pairwise disjoint and the children whose rule matters (those that are not rectangles) share one <c>clip-rule</c>;
/// otherwise the children are drawn opaque into a soft mask on a layer. One <c>text</c> child with no transform becomes
/// <c>PushClipGlyphs</c>; several, a transformed one, or a mixture of text and geometry become a soft mask. Children that have their
/// own <c>clip-path</c> intersect only themselves: one child with a clip path nests the two clips, several go to the soft mask.
/// </para>
/// <para>
/// <b>Errors.</b> A reference to something that is not a <c>clipPath</c> is ignored (<c>clip-path</c> is as if <c>none</c>, CSS Masking 1).
/// A reference cycle (a <c>clipPath</c> whose <c>clip-path</c>, or whose child's, reaches itself) reports PS1411 and makes the reference
/// invalid, so that it is ignored too. Text children report PS1410 once while no <see cref="ISvgTextClipSource"/> is available. Nesting
/// is bounded by <see cref="SvgNesting.Max"/> and the depth limit (PS1416).
/// </para>
/// </remarks>
internal sealed class SvgClipping
{
    private const int MaxDisjointCheck = 2048;

    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private static readonly SolidPaint s_black = new(new ColorF(0f, 0f, 0f, 1f));

    private readonly SvgDocument _document;
    private readonly Cascade _cascade;
    private readonly SvgLimits _limits;
    private readonly DiagnosticsReporter _reporter;
    private readonly IReadOnlyList<string> _languages;
    private readonly ISvgTextClipSource? _text;
    private readonly SvgBoundingBox _boxes;
    private readonly SvgNesting _nesting;
    private readonly HashSet<SvgElement> _active = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(SvgElement ClipPath, double Width, double Height), SvgClipPlan> _cache = [];

    /// <summary>Initializes the clipping of one interpretation.</summary>
    /// <param name="document">The document, whose <c>clipPath</c> and <c>use</c> references are looked up by <c>id</c>.</param>
    /// <param name="cascade">The cascade of the document.</param>
    /// <param name="limits">The limits and the reporter of PS1416.</param>
    /// <param name="reporter">The reporter that receives PS1410 and PS1411.</param>
    /// <param name="languages">The system languages of <c>systemLanguage</c>.</param>
    /// <param name="text">The source of glyph runs for text children, or <see langword="null"/> while there is none.</param>
    /// <param name="boxes">The bounding boxes of elements, for <c>objectBoundingBox</c> units of nested references.</param>
    /// <param name="nesting">The nesting of mask sub-lists.</param>
    internal SvgClipping(
        SvgDocument document,
        Cascade cascade,
        SvgLimits limits,
        DiagnosticsReporter reporter,
        IReadOnlyList<string> languages,
        ISvgTextClipSource? text,
        SvgBoundingBox boxes,
        SvgNesting nesting)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(boxes);
        ArgumentNullException.ThrowIfNull(nesting);
        _document = document;
        _cascade = cascade;
        _limits = limits;
        _reporter = reporter;
        _languages = languages;
        _text = text;
        _boxes = boxes;
        _nesting = nesting;
    }

    /// <summary>
    /// Resolves the <c>clip-path</c> property of an element to a plan.
    /// </summary>
    /// <param name="style">The style of the element that carries <c>clip-path</c>.</param>
    /// <param name="space">Where the plan applies.</param>
    /// <param name="plan">The plan, or <see langword="null"/> when the property is <c>none</c>, ignored or names no <c>clipPath</c>.</param>
    /// <returns><see langword="false"/> when the reference is in error (a cycle or a limit): the caller treats the property as <c>none</c>, and has already been told through PS1411 or PS1416.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and the limits are strict.</exception>
    internal bool TryResolveProperty(SvgStyle style, in SvgClipSpace space, out SvgClipPlan? plan)
    {
        ArgumentNullException.ThrowIfNull(style);
        plan = null;
        switch (SvgReferences.Parse(style.GetValue(CssProperty.ClipPath), out string id))
        {
            case SvgReferenceKind.None:
                return true;
            case SvgReferenceKind.Unsupported:
                ReportIgnored("clip-path value");
                return true;
            default:
                if (_document.GetElementById(id) is not { Name: "clipPath" } clipPath)
                {
                    return true;
                }

                if (!TryResolve(clipPath, space, out SvgClipPlan? resolved))
                {
                    return false;
                }

                plan = resolved;
                return true;
        }
    }

    /// <summary>Applies a plan to a builder by opening clip scopes and, where there is no path equivalent, a layer with a soft mask.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="builder">The builder whose current transform is the user space of the clipped element.</param>
    /// <param name="scopes">Receives the scopes that were opened, in order, also when the method returns <see langword="false"/>.</param>
    /// <param name="pending">The compositing of the element: the first layer that is opened takes it (and it becomes <see langword="null"/>), so that a blend mode acts on the page behind the element.</param>
    /// <returns><see langword="false"/> when nothing of the clipped element is inside the clip, or a limit dropped it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal bool Emit(SvgClipPlan plan, DisplayListBuilder builder, SvgScopeList scopes, ref SvgCompositing? pending)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(scopes);
        switch (plan.Kind)
        {
            case SvgClipKind.Empty:
                return false;
            case SvgClipKind.Path:
                builder.PushClip(builder.AddPath(plan.Geometry!), plan.Rule, plan.Antialias);
                scopes.Add(SvgScopeKind.Clip);
                break;
            case SvgClipKind.Glyphs:
                builder.PushClipGlyphs(builder.AddGlyphRun(plan.Run!));
                scopes.Add(SvgScopeKind.Clip);
                break;
            default:
                if (!EmitMask(plan, builder, scopes, ref pending))
                {
                    return false;
                }

                break;
        }

        foreach (SvgClipPlan intersection in plan.Intersections)
        {
            if (!Emit(intersection, builder, scopes, ref pending))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsFinite(in Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    private static bool IsInvertible(in Matrix3x2 matrix)
    {
        double determinant = ((double)matrix.M11 * matrix.M22) - ((double)matrix.M12 * matrix.M21);
        return determinant != 0.0 && double.IsFinite(determinant);
    }

    private static bool IsNone(string value)
    {
        return SvgReferences.Parse(value, out _) == SvgReferenceKind.None;
    }

    private static Path CreateRectangle(RectangleF bounds)
    {
        float right = bounds.X + bounds.Width;
        float bottom = bounds.Y + bounds.Height;
        return new PathBuilder()
            .MoveTo(new Vector2(bounds.X, bounds.Y))
            .LineTo(new Vector2(right, bounds.Y))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(bounds.X, bottom))
            .Close()
            .ToPath();
    }

    // A path of one closed subpath of four straight edges that are parallel to the axes, within rounding of a rotation by a quarter turn.
    private static bool TryGetRectangle(Path path, out RectangleF rectangle)
    {
        rectangle = default;
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> points = path.Points;
        bool explicitClose = verbs.Length == 6 && points.Length == 5;
        bool implicitClose = verbs.Length == 5 && points.Length == 4;
        if (!(explicitClose || implicitClose) || verbs[0] != PathVerb.MoveTo || verbs[^1] != PathVerb.Close)
        {
            return false;
        }

        for (int i = 1; i < verbs.Length - 1; i++)
        {
            if (verbs[i] != PathVerb.LineTo)
            {
                return false;
            }
        }

        if (explicitClose && points[4] != points[0])
        {
            return false;
        }

        Vector2 a = points[0];
        Vector2 b = points[1];
        Vector2 c = points[2];
        Vector2 d = points[3];
        float extent = Math.Max(1f, Math.Max(Math.Max(Math.Abs(a.X), Math.Abs(a.Y)), Math.Max(Math.Abs(c.X), Math.Abs(c.Y))));
        float epsilon = extent * 1e-5f;
        bool horizontalFirst = Near(a.Y, b.Y, epsilon) && Near(b.X, c.X, epsilon) && Near(c.Y, d.Y, epsilon) && Near(d.X, a.X, epsilon);
        bool verticalFirst = Near(a.X, b.X, epsilon) && Near(b.Y, c.Y, epsilon) && Near(c.X, d.X, epsilon) && Near(d.Y, a.Y, epsilon);
        if (!horizontalFirst && !verticalFirst)
        {
            return false;
        }

        float left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        float top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        float right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        float bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        rectangle = new RectangleF(left, top, right - left, bottom - top);
        return rectangle.Width > 0f && rectangle.Height > 0f;
    }

    private static bool Near(float a, float b, float epsilon)
    {
        return Math.Abs(a - b) <= epsilon;
    }

    private static bool Overlap(RectangleF a, RectangleF b)
    {
        return a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
    }

    private static void Append(PathBuilder builder, Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    builder.MoveTo(points[next++]);
                    break;
                case PathVerb.LineTo:
                    builder.LineTo(points[next++]);
                    break;
                case PathVerb.QuadTo:
                    builder.QuadTo(points[next], points[next + 1]);
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    builder.CubicTo(points[next], points[next + 1], points[next + 2]);
                    next += 3;
                    break;
                default:
                    builder.Close();
                    break;
            }
        }
    }

    private bool TryResolve(SvgElement clipPath, in SvgClipSpace space, out SvgClipPlan? plan)
    {
        plan = null;
        if (space.Level >= SvgNesting.Max)
        {
            _limits.Exceeded(SvgLimits.DepthId, SvgNesting.Max, (long)space.Level + 1, s_location);
            return false;
        }

        if (!_active.Add(clipPath))
        {
            ReportCycle(clipPath.Id ?? "clipPath");
            return false;
        }

        try
        {
            plan = Build(clipPath, space);
            return plan is not null;
        }
        finally
        {
            _active.Remove(clipPath);
        }
    }

    private SvgClipPlan? Build(SvgElement clipPath, in SvgClipSpace space)
    {
        SvgStyle style = _cascade.GetStyle(clipPath);
        var context = SvgLengthContext.ForElement(style, space.ViewportWidth, space.ViewportHeight);
        bool boundingBoxUnits = string.Equals(clipPath.GetAttribute("clipPathUnits")?.Trim(), "objectBoundingBox", StringComparison.Ordinal);
        bool cacheable = !boundingBoxUnits && space.Matrix.IsIdentity && IsNone(style.GetValue(CssProperty.ClipPath));
        (SvgElement, double, double) key = (clipPath, space.ViewportWidth, space.ViewportHeight);
        if (cacheable && _cache.TryGetValue(key, out SvgClipPlan? cached))
        {
            return cached;
        }

        Matrix3x2 content = Matrix3x2.Identity;
        if (boundingBoxUnits)
        {
            if (space.Bounds() is not { Width: > 0f, Height: > 0f } box)
            {
                return SvgClipPlan.Empty;
            }

            content = new Matrix3x2(box.Width, 0f, 0f, box.Height, box.X, box.Y);
        }

        if (!SvgTransformList.TryGetElementTransform(clipPath, style, context, out Matrix3x2 clipTransform))
        {
            ReportIgnored("transform");
            clipTransform = Matrix3x2.Identity;
        }

        if (!IsInvertible(clipTransform))
        {
            return SvgClipPlan.Empty;
        }

        content = content * clipTransform * space.Matrix;
        if (!IsFinite(content))
        {
            return SvgClipPlan.Empty;
        }

        var items = new List<SvgClipItem>();
        foreach (SvgNode node in clipPath.Nodes)
        {
            if (node is SvgElement child && !TryAddChild(child, space, content, items))
            {
                return null;
            }
        }

        // The clip-path of the clipPath element itself intersects the result, in the space of the clipped element.
        if (!TryResolveProperty(style, space with { Level = space.Level + 1 }, out SvgClipPlan? nested))
        {
            return null;
        }

        SvgClipPlan result = Classify(items, nested);
        if (cacheable)
        {
            _cache[key] = result;
        }

        return result;
    }

    private bool TryAddChild(SvgElement child, in SvgClipSpace space, in Matrix3x2 content, List<SvgClipItem> items)
    {
        bool isUse = child.Name == "use";
        if (!isUse && !SvgShapes.IsShape(child.Name) && child.Name != "text")
        {
            return true;
        }

        SvgStyle childStyle = _cascade.GetStyle(child);
        if (!IsRenderedChild(child, childStyle))
        {
            return true;
        }

        var childContext = SvgLengthContext.ForElement(childStyle, space.ViewportWidth, space.ViewportHeight);
        SvgElement geometryElement = child;
        SvgStyle geometryStyle = childStyle;
        SvgLengthContext geometryContext = childContext;
        Matrix3x2 own = GetTransform(child, childStyle, childContext);
        Matrix3x2 toGeometry = own;
        if (isUse)
        {
            // The use contributes the shape or text that it names: p -> target transform -> translate(x, y) -> transform of the use.
            if (!TryGetUseTarget(child, out SvgElement? target))
            {
                return true;
            }

            geometryElement = target;
            geometryStyle = _cascade.ComputeStyle(target, childStyle);
            if (!IsRenderedChild(target, geometryStyle))
            {
                return true;
            }

            geometryContext = SvgLengthContext.ForElement(geometryStyle, space.ViewportWidth, space.ViewportHeight);
            double x = childContext.Resolve(child.GetAttribute("x"), SvgLengthAxis.X, 0.0);
            double y = childContext.Resolve(child.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
            var translation = new Matrix3x2(1f, 0f, 0f, 1f, (float)x, (float)y);
            toGeometry = GetTransform(target, geometryStyle, geometryContext) * translation * own;
        }

        Matrix3x2 total = toGeometry * content;
        if (!IsFinite(total) || !IsInvertible(toGeometry))
        {
            return true;
        }

        FillRule rule = geometryStyle.GetValue(CssProperty.ClipRule) == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;
        Path? geometry = null;
        GlyphRun? run = null;
        if (geometryElement.Name == "text")
        {
            if (_text is null)
            {
                ReportIgnored("clip-path text");
                return true;
            }

            if (!_text.TryCreateGlyphRun(geometryElement, geometryStyle, geometryContext, out run))
            {
                return true;
            }
        }
        else
        {
            if (SvgShapes.CreatePath(geometryElement, geometryContext, _reporter) is not { } path)
            {
                return true;
            }

            try
            {
                geometry = PathTransform.Transform(path, total);
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        // The clip-path properties of the child (and of the target of a use) are in the local space of the element that carries them.
        var childClips = new List<SvgClipPlan>(2);
        bool empty;
        if (isUse)
        {
            if (!TryAddChildClip(child, childStyle, space, own * content, childClips, out empty))
            {
                return false;
            }

            if (empty)
            {
                return true;
            }
        }

        if (!TryAddChildClip(geometryElement, geometryStyle, space, total, childClips, out empty))
        {
            return false;
        }

        if (empty)
        {
            return true;
        }

        items.Add(new SvgClipItem(geometry, rule, run, total, childClips, SvgRenderingHints.IsAntialiased(geometryStyle)));
        return true;
    }

    // Resolves the clip-path property of one child element; the child contributes nothing when its clip path covers nothing.
    private bool TryAddChildClip(SvgElement owner, SvgStyle ownerStyle, in SvgClipSpace space, Matrix3x2 matrix, List<SvgClipPlan> clips, out bool empty)
    {
        empty = false;
        if (IsNone(ownerStyle.GetValue(CssProperty.ClipPath)))
        {
            return true;
        }

        double width = space.ViewportWidth;
        double height = space.ViewportHeight;
        Func<RectangleF?> bounds = () => _boxes.Compute(owner, ownerStyle, width, height);
        if (!TryResolveProperty(ownerStyle, new SvgClipSpace(bounds, width, height, matrix, space.Level + 1), out SvgClipPlan? plan))
        {
            return false;
        }

        if (plan is { Kind: SvgClipKind.Empty })
        {
            empty = true;
        }
        else if (plan is not null)
        {
            clips.Add(plan);
        }

        return true;
    }

    private bool IsRenderedChild(SvgElement element, SvgStyle style)
    {
        return !SvgPainter.IsDisplayNone(style) && SvgPainter.IsVisible(style) && SvgSwitch.IsConditionTrue(element, _languages);
    }

    private Matrix3x2 GetTransform(SvgElement element, SvgStyle style, in SvgLengthContext context)
    {
        if (!SvgTransformList.TryGetElementTransform(element, style, context, out Matrix3x2 transform))
        {
            ReportIgnored("transform");
            return Matrix3x2.Identity;
        }

        return transform;
    }

    // SVG 1.1 section 14.3.5: the use element of a clipPath references a shape or a text element directly, never a group or another use.
    private bool TryGetUseTarget(SvgElement use, [NotNullWhen(true)] out SvgElement? target)
    {
        target = null;
        string href = use.GetAttribute(SvgNames.Href)?.Trim() ?? string.Empty;
        if (href.Length < 2 || href[0] != '#')
        {
            return false;
        }

        string id = href.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(href[1..]) : href[1..];
        if (_document.GetElementById(id) is { } element && (SvgShapes.IsShape(element.Name) || element.Name == "text"))
        {
            target = element;
            return true;
        }

        return false;
    }

    private static SvgClipPlan Classify(List<SvgClipItem> items, SvgClipPlan? nested)
    {
        if (items.Count == 0 || nested is { Kind: SvgClipKind.Empty })
        {
            return SvgClipPlan.Empty;
        }

        if (items.Count == 1)
        {
            SvgClipItem item = items[0];
            IReadOnlyList<SvgClipPlan> clips = Intersections(item.ChildClips, nested);
            if (item.Geometry is not null)
            {
                return SvgClipPlan.ForPath(item.Geometry, item.Rule, clips, item.Antialias);
            }

            if (item.RunTransform.IsIdentity)
            {
                return SvgClipPlan.ForGlyphs(item.Run!, clips);
            }

            // A transformed glyph run has no clip command of its own: the transform would also move what is clipped.
            return SvgClipPlan.ForMask(items, Intersections([], nested));
        }

        if (TryCombine(items, out Path? combined, out FillRule rule))
        {
            return SvgClipPlan.ForPath(combined, rule, Intersections([], nested), items.Exists(static item => item.Antialias));
        }

        return SvgClipPlan.ForMask(items, Intersections([], nested));
    }

    private static IReadOnlyList<SvgClipPlan> Intersections(IReadOnlyList<SvgClipPlan> first, SvgClipPlan? nested)
    {
        if (nested is null)
        {
            return first;
        }

        var list = new List<SvgClipPlan>(first.Count + 1);
        list.AddRange(first);
        list.Add(nested);
        return list;
    }

    // Several children become one path when they are all rectangles, or when no two of their bounding boxes overlap and one clip-rule fits all.
    private static bool TryCombine(List<SvgClipItem> items, [NotNullWhen(true)] out Path? combined, out FillRule rule)
    {
        combined = null;
        rule = FillRule.NonZero;
        var rectangles = new RectangleF[items.Count];
        bool allRectangles = true;
        foreach (SvgClipItem item in items)
        {
            if (item.Geometry is null || item.ChildClips.Count > 0)
            {
                return false;
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (!TryGetRectangle(items[i].Geometry!, out rectangles[i]))
            {
                allRectangles = false;
                break;
            }
        }

        var builder = new PathBuilder();
        if (allRectangles)
        {
            // Rectangles are rebuilt in one direction, so that overlapping ones add up under the nonzero rule.
            foreach (RectangleF rectangle in rectangles)
            {
                Append(builder, CreateRectangle(rectangle));
            }

            combined = builder.ToPath();
            return true;
        }

        if (items.Count > MaxDisjointCheck)
        {
            return false;
        }

        bool ruleSet = false;
        var bounds = new RectangleF[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            bounds[i] = items[i].Geometry!.Bounds;
            bool isRectangle = TryGetRectangle(items[i].Geometry!, out _);
            if (!isRectangle)
            {
                if (ruleSet && rule != items[i].Rule)
                {
                    return false;
                }

                rule = items[i].Rule;
                ruleSet = true;
            }
        }

        // Sorted by left edge, a box can overlap only the boxes that start before it ends.
        int[] order = new int[items.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => bounds[a].Left.CompareTo(bounds[b].Left));
        for (int i = 0; i < order.Length; i++)
        {
            RectangleF current = bounds[order[i]];
            for (int j = i + 1; j < order.Length && bounds[order[j]].Left < current.Right; j++)
            {
                if (Overlap(current, bounds[order[j]]))
                {
                    return false;
                }
            }
        }

        foreach (SvgClipItem item in items)
        {
            Append(builder, item.Geometry!);
        }

        combined = builder.ToPath();
        return true;
    }

    private bool EmitMask(SvgClipPlan plan, DisplayListBuilder builder, SvgScopeList scopes, ref SvgCompositing? pending)
    {
        if (!_nesting.TryEnter())
        {
            return false;
        }

        SubListId id;
        try
        {
            DisplayListBuilder sub = builder.BeginSubList();
            PaintId black = sub.AddPaint(s_black);
            foreach (SvgClipItem item in plan.Items)
            {
                var inner = new SvgScopeList();
                SvgCompositing? none = null;
                bool inside = true;
                foreach (SvgClipPlan clip in item.ChildClips)
                {
                    if (!Emit(clip, sub, inner, ref none))
                    {
                        inside = false;
                        break;
                    }
                }

                if (inside && item.Geometry is not null)
                {
                    sub.FillPath(sub.AddPath(item.Geometry), black, item.Rule);
                }
                else if (inside && item.Run is not null)
                {
                    sub.PushTransform(item.RunTransform);
                    sub.DrawGlyphRun(sub.AddGlyphRun(item.Run), black);
                    sub.PopTransform();
                }

                inner.CloseAll(sub);
            }

            id = sub.EndSubList();
        }
        finally
        {
            _nesting.Leave();
        }

        SvgCompositing? taken = pending;
        var parameters = new LayerParams(
            taken?.Opacity ?? 1f,
            taken?.Blend ?? BlendMode.Normal,
            isolated: true,
            mask: SoftMask.CreateAlpha(id));
        builder.PushLayer(parameters);
        scopes.Add(SvgScopeKind.Layer);
        pending = null;
        return true;
    }

    private void ReportIgnored(string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            _reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: key);
        }
    }

    private void ReportCycle(string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgReferenceCycle))
        {
            _reporter.Report(DiagnosticDescriptors.SvgReferenceCycle, s_location, deduplicationKey: "clipPath " + key);
        }
    }
}
