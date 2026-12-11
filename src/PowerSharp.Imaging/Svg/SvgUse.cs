// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Svg;

/// <summary>How the instantiation of a <c>use</c> element ended (<see cref="SvgUseExpander.Enter"/>).</summary>
internal enum SvgUseStatus : byte
{
    /// <summary>The target is to be rendered: <see cref="SvgUseInstance.Target"/> and the transforms are set, and the caller leaves the instance with <see cref="SvgUseExpander.Leave"/> when it is done.</summary>
    Instantiated,

    /// <summary>Nothing is rendered, silently: the <c>use</c> has no <c>href</c>, names no element, or names an element that is not rendered by itself (<c>defs</c>, a gradient, a clip path).</summary>
    NoTarget,

    /// <summary>The <c>href</c> does not start with <c>#</c>: it names another document, which <c>use</c> does not load (PS1412).</summary>
    External,

    /// <summary>The target contains the <c>use</c> or one of the <c>use</c> elements that are being instantiated: a self-reference or a cycle (PS1411).</summary>
    Cycle,

    /// <summary>A limit stopped the instantiation: <c>MaxSvgUseExpansions</c> (every later <c>use</c> is refused too) or the nesting limit (PS1416).</summary>
    LimitReached,

    /// <summary>The target is a <c>symbol</c> or <c>svg</c> whose viewport is empty or in error (zero or negative size or <c>viewBox</c>), which disables rendering.</summary>
    NotRenderable,
}

/// <summary>
/// The outcome of instantiating one <c>use</c> element (spec 14 section 6.9.1, FR-IMG-502, FR-IMG-522): which element is rendered, the
/// style it inherits with, and the transforms and clip that the instantiation adds.
/// </summary>
/// <remarks>
/// <para>
/// The caller draws an instantiated <c>use</c> as a group: first the <c>transform</c> attribute of the <c>use</c> element, as for every
/// element, then <see cref="ClipTransform"/> and, when <see cref="Clips"/> is set, a clip to <see cref="ClipBounds"/>, then
/// <see cref="ContentTransform"/> and the target with <see cref="TargetStyle"/>, whose inheritance parent is the style of the
/// <c>use</c> element. The transforms follow the row-vector convention of the library (<c>p' = p × M</c>), and the transform of a
/// target that is neither a <c>symbol</c> nor an <c>svg</c> is applied by the caller as for any element.
/// </para>
/// <para>
/// Percentages inside the target refer to <see cref="ContentViewportWidth"/> and <see cref="ContentViewportHeight"/>: the size of the
/// <c>viewBox</c> of a <c>symbol</c> or <c>svg</c> target (or its viewport without one), and the size of the viewport that the
/// <c>use</c> lies in for any other target.
/// </para>
/// </remarks>
internal readonly struct SvgUseInstance
{
    private readonly SvgViewport _viewport;

    internal SvgUseInstance(SvgUseStatus status, SvgElement use)
    {
        Status = status;
        Use = use;
        Target = null;
        TargetStyle = null;
        Translation = Matrix3x2.Identity;
        _viewport = default;
        HasViewport = false;
        ContentViewportWidth = 0.0;
        ContentViewportHeight = 0.0;
    }

    internal SvgUseInstance(
        SvgElement use,
        SvgElement target,
        SvgStyle targetStyle,
        Matrix3x2 translation,
        bool hasViewport,
        SvgViewport viewport,
        double contentViewportWidth,
        double contentViewportHeight)
    {
        Status = SvgUseStatus.Instantiated;
        Use = use;
        Target = target;
        TargetStyle = targetStyle;
        Translation = translation;
        HasViewport = hasViewport;
        _viewport = viewport;
        ContentViewportWidth = contentViewportWidth;
        ContentViewportHeight = contentViewportHeight;
    }

    /// <summary>Gets how the instantiation ended.</summary>
    internal SvgUseStatus Status { get; }

    /// <summary>Gets the <c>use</c> element.</summary>
    internal SvgElement Use { get; }

    /// <summary>Gets the element to render; <see langword="null"/> unless <see cref="Status"/> is <see cref="SvgUseStatus.Instantiated"/>.</summary>
    internal SvgElement? Target { get; }

    /// <summary>Gets the style of the target, computed with the style of the <c>use</c> element as its inheritance parent (FR-IMG-522); <see langword="null"/> unless instantiated.</summary>
    internal SvgStyle? TargetStyle { get; }

    /// <summary>Gets the translation by the <c>x</c> and <c>y</c> of the <c>use</c> element, applied to the clip and the content alike.</summary>
    internal Matrix3x2 Translation { get; }

    /// <summary>Gets a value that tells whether the target is a <c>symbol</c> or <c>svg</c>, which establishes a viewport of the size that the <c>use</c> gives it.</summary>
    internal bool HasViewport { get; }

    /// <summary>Gets the width that percentages inside the target refer to.</summary>
    internal double ContentViewportWidth { get; }

    /// <summary>Gets the height that percentages inside the target refer to.</summary>
    internal double ContentViewportHeight { get; }

    /// <summary>Gets a value that tells whether the instantiation renders the target.</summary>
    internal bool IsInstantiated => Status == SvgUseStatus.Instantiated;

    /// <summary>Gets the transform that places the clip rectangle: the translation of the <c>use</c> element.</summary>
    internal Matrix3x2 ClipTransform => Translation;

    /// <summary>Gets a value that tells whether the content is clipped to <see cref="ClipBounds"/> (a viewport whose <c>overflow</c> is not <c>visible</c> or <c>auto</c>).</summary>
    internal bool Clips => HasViewport && _viewport.Clips;

    /// <summary>Gets the clip rectangle, in the space that <see cref="ClipTransform"/> maps to the user space of the <c>use</c> element; empty without a viewport.</summary>
    internal RectangleF ClipBounds => HasViewport ? _viewport.Bounds : default;

    /// <summary>Gets the transform from the user space of the target's content to the user space of the <c>use</c> element: the <c>viewBox</c> transform of a <c>symbol</c> or <c>svg</c> followed by the translation.</summary>
    internal Matrix3x2 ContentTransform => HasViewport ? _viewport.Transform * Translation : Translation;
}

/// <summary>
/// Instantiates the <c>use</c> elements of one interpretation (spec 14 section 6.9.1 and 6.9.11, FR-IMG-502, FR-IMG-522, TR-IMG-013): it
/// resolves the target of a <c>use</c>, refuses self-references and cycles (PS1411), counts the instantiations against
/// <c>MaxSvgUseExpansions</c> and bounds their nesting by <c>MaxSvgDepth</c> (PS1416), and computes the translation, the viewport of a
/// <c>symbol</c> or <c>svg</c> target and the style that the instance inherits with.
/// </summary>
/// <remarks>
/// <para>
/// <b>Protocol.</b> The interpreter calls <see cref="Enter"/> for each <c>use</c> it meets; when the instance is
/// <see cref="SvgUseStatus.Instantiated"/> it renders the target and then calls <see cref="Leave"/>. The expander keeps the
/// <c>use</c> elements that are being instantiated, so a target that contains one of them (or the <c>use</c> element itself) is a cycle:
/// the reference that closes the cycle is refused and the rest of the document renders. A target that contains the <c>use</c> element
/// is refused at once, without rendering the target a first time.
/// </para>
/// <para>
/// <b>Limits.</b> An exponential <c>use</c> bomb (every level instantiates the next one twice) reaches <c>MaxSvgUseExpansions</c>
/// after that many instantiations: PS1416 is reported once, the limit applies to every later <c>use</c> too
/// (<see cref="IsExhausted"/>), and the interpreter stops with what it produced (spec 14 section 6.9.11). With
/// <see cref="ImageLimits.Action"/> set to <see cref="LimitAction.Fail"/> the limit throws <see cref="ResourceLimitExceededException"/>
/// instead. The nesting of instances is bounded by <c>MaxSvgDepth</c>, so that a chain of distinct <c>use</c> elements cannot exhaust the stack of
/// a caller that recurses. The cost of an <see cref="Enter"/> is the depth of the <c>use</c> element, never the size of the document.
/// </para>
/// <para>An instance belongs to one interpretation and is not safe for concurrent use.</para>
/// </remarks>
internal sealed class SvgUseExpander
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    /// <summary>Gets the identifier of <c>MaxSvgUseExpansions</c>, the most <c>use</c> instantiations of an interpretation (a limit of chapter 14).</summary>
    internal static LimitId ExpansionsId { get; } = new("MaxSvgUseExpansions");

    private readonly SvgDocument _document;
    private readonly Cascade _cascade;
    private readonly DiagnosticsReporter _reporter;
    private readonly SvgLimits _limits;
    private readonly int _maxExpansions;
    private readonly List<SvgElement> _active = [];
    private readonly Dictionary<SvgElement, int> _containers = new(ReferenceEqualityComparer.Instance);
    private int _expansions;

    /// <summary>Initializes the expander of one interpretation.</summary>
    /// <param name="document">The document that the <c>use</c> elements belong to; their targets are looked up by <c>id</c> in it.</param>
    /// <param name="cascade">The cascade of the document, which computes the style of a target under the style of its <c>use</c>.</param>
    /// <param name="limits">The limits: <see cref="ImageLimits.MaxSvgUseExpansions"/>, <see cref="ImageLimits.MaxSvgDepth"/> and <see cref="ImageLimits.Action"/>.</param>
    /// <param name="reporter">The reporter that receives PS1411, PS1412 and PS1416.</param>
    internal SvgUseExpander(SvgDocument document, Cascade cascade, ImageLimits limits, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        _document = document;
        _cascade = cascade;
        _reporter = reporter;
        _limits = new SvgLimits(limits, reporter);
        _maxExpansions = limits.MaxSvgUseExpansions;
    }

    /// <summary>Gets the number of instantiations so far (the instances that <see cref="Enter"/> returned as <see cref="SvgUseStatus.Instantiated"/> or <see cref="SvgUseStatus.NotRenderable"/>).</summary>
    internal int ExpansionCount => _expansions;

    /// <summary>Gets the number of instances that are being rendered now: the nesting of <c>use</c> elements.</summary>
    internal int Depth => _active.Count;

    /// <summary>Gets a value that tells whether <c>MaxSvgUseExpansions</c> was reached: no further <c>use</c> is instantiated, and the interpreter is to stop (spec 14 section 6.9.11).</summary>
    internal bool IsExhausted { get; private set; }

    /// <summary>Tells whether an element is rendered when a <c>use</c> names it: the graphics and structural elements of SVG 1.1 section 5.6 (<c>symbol</c> and <c>svg</c> included).</summary>
    /// <param name="name">The local name of the element.</param>
    /// <returns><see langword="true"/> for an element that can be instantiated.</returns>
    internal static bool IsInstantiable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name is "a" or "circle" or "ellipse" or "g" or "image" or "line" or "path" or "polygon" or "polyline" or "rect"
            or "svg" or "switch" or "symbol" or "text" or "use";
    }

    /// <summary>
    /// Instantiates a <c>use</c> element (FR-IMG-522): the target is looked up, checked against cycles and limits, and given its
    /// translation, viewport and style.
    /// </summary>
    /// <param name="use">The <c>use</c> element.</param>
    /// <param name="useStyle">The style of the <c>use</c> element, which the target inherits from.</param>
    /// <param name="context">The length context of the <c>use</c> element: its font size and the viewport that it lies in, for <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c>.</param>
    /// <returns>The instance. Only an <see cref="SvgUseStatus.Instantiated"/> instance is to be left again with <see cref="Leave"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded and <see cref="ImageLimits.Action"/> is <see cref="LimitAction.Fail"/>.</exception>
    internal SvgUseInstance Enter(SvgElement use, SvgStyle useStyle, in SvgLengthContext context)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(useStyle);
        if (!string.Equals(use.Name, "use", StringComparison.Ordinal))
        {
            return new SvgUseInstance(SvgUseStatus.NoTarget, use);
        }

        if (IsExhausted)
        {
            return new SvgUseInstance(SvgUseStatus.LimitReached, use);
        }

        string href = use.GetAttribute(SvgNames.Href)?.Trim() ?? string.Empty;
        if (href.Length == 0)
        {
            return new SvgUseInstance(SvgUseStatus.NoTarget, use);
        }

        if (href[0] != '#')
        {
            // A use of another document: external content comes only through the resolver, and use has no resolver path (P2, spec 14 section 6.9.11).
            if (_reporter.IsEnabled(DiagnosticDescriptors.ExternalImageResourceBlocked))
            {
                _reporter.Report(DiagnosticDescriptors.ExternalImageResourceBlocked, s_location, deduplicationKey: "use " + href);
            }

            return new SvgUseInstance(SvgUseStatus.External, use);
        }

        string id = href.Length > 1 && href.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(href[1..]) : href[1..];
        if (id.Length == 0 || _document.GetElementById(id) is not { } target || !IsInstantiable(target.Name))
        {
            return new SvgUseInstance(SvgUseStatus.NoTarget, use);
        }

        if (IsCycle(use, target))
        {
            if (_reporter.IsEnabled(DiagnosticDescriptors.SvgReferenceCycle))
            {
                _reporter.Report(DiagnosticDescriptors.SvgReferenceCycle, s_location, deduplicationKey: "use " + id);
            }

            return new SvgUseInstance(SvgUseStatus.Cycle, use);
        }

        if (_active.Count >= _limits.MaxDepth)
        {
            _limits.Exceeded(SvgLimits.DepthId, _limits.MaxDepth, (long)_active.Count + 1, s_location);
            return new SvgUseInstance(SvgUseStatus.LimitReached, use);
        }

        if (_expansions >= _maxExpansions)
        {
            IsExhausted = true;
            _limits.Exceeded(ExpansionsId, _maxExpansions, (long)_expansions + 1, s_location);
            return new SvgUseInstance(SvgUseStatus.LimitReached, use);
        }

        _expansions++;
        SvgStyle targetStyle = _cascade.ComputeStyle(target, useStyle);
        double x = context.Resolve(use.GetAttribute("x"), SvgLengthAxis.X, 0.0);
        double y = context.Resolve(use.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
        var translation = new Matrix3x2(1f, 0f, 0f, 1f, Entry(x), Entry(y));
        if (!float.IsFinite(translation.M31) || !float.IsFinite(translation.M32))
        {
            translation = Matrix3x2.Identity;
        }

        bool hasViewport = target.Name is "symbol" or "svg";
        SvgViewport viewport = default;
        double contentWidth = context.ViewportWidth;
        double contentHeight = context.ViewportHeight;
        if (hasViewport)
        {
            viewport = CreateViewport(use, target, targetStyle, context);
            if (!viewport.IsRenderable)
            {
                return new SvgUseInstance(SvgUseStatus.NotRenderable, use);
            }

            contentWidth = viewport.UserWidth;
            contentHeight = viewport.UserHeight;
        }

        _active.Add(use);
        for (SvgElement? element = use; element is not null; element = element.Parent)
        {
            _containers[element] = _containers.GetValueOrDefault(element) + 1;
        }

        return new SvgUseInstance(use, target, targetStyle, translation, hasViewport, viewport, contentWidth, contentHeight);
    }

    /// <summary>Leaves an instance that <see cref="Enter"/> returned as <see cref="SvgUseStatus.Instantiated"/>, after its target was rendered.</summary>
    /// <param name="instance">The instance.</param>
    internal void Leave(in SvgUseInstance instance)
    {
        if (!instance.IsInstantiated || _active.Count == 0 || !ReferenceEquals(_active[^1], instance.Use))
        {
            return;
        }

        _active.RemoveAt(_active.Count - 1);
        for (SvgElement? element = instance.Use; element is not null; element = element.Parent)
        {
            int count = _containers[element] - 1;
            if (count == 0)
            {
                _containers.Remove(element);
            }
            else
            {
                _containers[element] = count;
            }
        }
    }

    // The viewport of a symbol or svg target (SVG 1.1 section 5.6): width and height of the use replace those of the target, which
    // default to 100% of the viewport that the use lies in; a nested svg keeps its own x and y, a symbol starts at the origin.
    private static SvgViewport CreateViewport(SvgElement use, SvgElement target, SvgStyle targetStyle, in SvgLengthContext context)
    {
        var targetContext = SvgLengthContext.ForElement(targetStyle, context.ViewportWidth, context.ViewportHeight);
        double x = 0.0;
        double y = 0.0;
        if (string.Equals(target.Name, "svg", StringComparison.Ordinal))
        {
            x = targetContext.Resolve(target.GetAttribute("x"), SvgLengthAxis.X, 0.0);
            y = targetContext.Resolve(target.GetAttribute("y"), SvgLengthAxis.Y, 0.0);
        }

        double width = ResolveSize(use, target, "width", targetContext, SvgLengthAxis.X, context.ViewportWidth);
        double height = ResolveSize(use, target, "height", targetContext, SvgLengthAxis.Y, context.ViewportHeight);
        return SvgViewport.Create(
            x,
            y,
            width,
            height,
            SvgViewport.GetViewBox(target),
            SvgViewport.GetAspectRatio(target),
            SvgViewport.ClipsOverflow(targetStyle.GetValue(CssProperty.Overflow)));
    }

    private static double ResolveSize(SvgElement use, SvgElement target, string name, in SvgLengthContext context, SvgLengthAxis axis, double fallback)
    {
        if (use.GetAttribute(name) is { } own && SvgLength.TryParse(own, out SvgLength length))
        {
            return context.Resolve(length, axis);
        }

        return context.Resolve(target.GetAttribute(name), axis, fallback);
    }

    // The target contains the use (a self-reference), or one of the use elements that are being instantiated: instantiating it would
    // render that use again.
    private bool IsCycle(SvgElement use, SvgElement target)
    {
        for (SvgElement? element = use; element is not null; element = element.Parent)
        {
            if (ReferenceEquals(element, target))
            {
                return true;
            }
        }

        return _containers.ContainsKey(target);
    }

    // Converts to float once; adding +0.0 turns negative zero into positive zero (the convention of SvgViewport).
    private static float Entry(double value)
    {
        return (float)(value + 0.0);
    }
}
